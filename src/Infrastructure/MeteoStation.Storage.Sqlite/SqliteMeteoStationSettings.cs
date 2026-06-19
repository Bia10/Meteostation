using System.Globalization;
using System.Text.Json;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteMeteoStationSettings : IMeteoStationSettings
{
    private const string SettingsKey = "runtime";

    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteSchemaInitializer _initializer;
    private readonly MeteoStationOptions _startupOptions;
    private readonly SemaphoreSlim _initializeLock = new(1, 1);
    private readonly Lock _stateLock = new();
    private bool _initialized;
    private MeteoStationRuntimeSettings _current;
    private DateTimeOffset _updatedAtUtc;

    public SqliteMeteoStationSettings(
        SqliteConnectionFactory factory,
        SqliteSchemaInitializer initializer,
        IOptions<MeteoStationOptions> startupOptions
    )
    {
        _factory = factory;
        _initializer = initializer;
        _startupOptions = startupOptions.Value;
        _current = MeteoStationRuntimeSettings.FromOptions(_startupOptions);
        _updatedAtUtc = DateTimeOffset.UtcNow;
    }

    public MeteoStationRuntimeSettings Current
    {
        get
        {
            lock (_stateLock)
            {
                return _current.Clone();
            }
        }
    }

    public DateTimeOffset UpdatedAtUtc
    {
        get
        {
            lock (_stateLock)
            {
                return _updatedAtUtc;
            }
        }
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return;
        }

        await _initializeLock.WaitAsync(cancellationToken);
        try
        {
            if (_initialized)
            {
                return;
            }

            await _initializer.InitializeAsync(cancellationToken);
            await LoadAsync(cancellationToken);
            _initialized = true;
        }
        finally
        {
            _initializeLock.Release();
        }
    }

    public ValueTask<MeteoStationRuntimeSettings> LoadAsync(CancellationToken cancellationToken)
    {
        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
SELECT value_json, updated_at_utc
FROM app_settings
WHERE key = $key;
"""
        );
        command.Parameters.Add("$key", SettingsKey);

        using var reader = command.ExecuteReader();
        MeteoStationRuntimeSettings settings;
        DateTimeOffset updatedAtUtc;
        if (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            settings =
                JsonSerializer.Deserialize(
                    reader.GetString(0),
                    SqliteSettingsJsonContext.Default.MeteoStationRuntimeSettings
                ) ?? MeteoStationRuntimeSettings.FromOptions(_startupOptions);
            updatedAtUtc = DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
        }
        else
        {
            settings = MeteoStationRuntimeSettings.FromOptions(_startupOptions);
            updatedAtUtc = DateTimeOffset.UtcNow;
        }

        settings = Normalize(settings);
        lock (_stateLock)
        {
            _current = settings.Clone();
            _updatedAtUtc = updatedAtUtc;
        }

        return ValueTask.FromResult(settings.Clone());
    }

    public async ValueTask ApplyAsync(MeteoStationRuntimeSettings settings, CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken);

        settings = Normalize(settings);
        string valueJson = JsonSerializer.Serialize(
            settings,
            SqliteSettingsJsonContext.Default.MeteoStationRuntimeSettings
        );
        var updatedAtUtc = DateTimeOffset.UtcNow;

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
INSERT INTO app_settings (key, value_json, updated_at_utc)
VALUES ($key, $value_json, $updated_at_utc)
ON CONFLICT(key) DO UPDATE SET
    value_json = $value_json,
    updated_at_utc = $updated_at_utc;
"""
        );
        command.Parameters.Add("$key", SettingsKey);
        command.Parameters.Add("$value_json", valueJson);
        command.Parameters.Add("$updated_at_utc", updatedAtUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();

        lock (_stateLock)
        {
            _current = settings.Clone();
            _updatedAtUtc = updatedAtUtc;
        }
    }

    private MeteoStationRuntimeSettings Normalize(MeteoStationRuntimeSettings settings)
    {
        var defaults = MeteoStationRuntimeSettings.FromOptions(_startupOptions);
        Dictionary<string, RuntimeAdapterSettings> persistedAdapters = new(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in settings.Adapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                persistedAdapters[adapter.Serial] = adapter;
            }
        }

        return new MeteoStationRuntimeSettings
        {
            Acquisition = settings.Acquisition ?? defaults.Acquisition,
            Rules = settings.Rules ?? defaults.Rules,
            Ui = settings.Ui ?? defaults.Ui,
            Adapters =
            [
                .. defaults.Adapters.Select(adapter =>
                {
                    persistedAdapters.TryGetValue(adapter.Serial, out var persisted);
                    return new RuntimeAdapterSettings
                    {
                        Name = string.IsNullOrWhiteSpace(persisted?.Name) ? adapter.Name : persisted.Name,
                        Serial = adapter.Serial,
                        I2cFrequencyKHz = persisted?.I2cFrequencyKHz ?? adapter.I2cFrequencyKHz,
                        PeriodMs = persisted?.PeriodMs ?? adapter.PeriodMs,
                    };
                }),
            ],
        };
    }
}
