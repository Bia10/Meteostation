using System.Globalization;
using System.Text.Json;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteMeteoStationSettings(
    SqliteConnectionFactory factory,
    SqliteSchemaInitializer initializer,
    IOptions<MeteoStationOptions> startupOptions
) : IMeteoStationSettings, IDisposable, IAsyncDisposable
{
    private const string SettingsKey = "runtime";

    private readonly SqliteConnectionFactory _factory = factory;
    private readonly SqliteSchemaInitializer _initializer = initializer;
    private readonly MeteoStationOptions _startupOptions = startupOptions.Value;
    private readonly SemaphoreSlim _initializeLock = new(1, 1);
    private readonly Lock _stateLock = new();
    private bool _initialized;
    private int _disposeState;
    private MeteoStationRuntimeSettings _current = MeteoStationRuntimeSettings.FromOptions(startupOptions.Value);
    private DateTimeOffset _updatedAtUtc = DateTimeOffset.UtcNow;

    public MeteoStationRuntimeSettings Current
    {
        get
        {
            ThrowIfDisposed();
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
            ThrowIfDisposed();
            lock (_stateLock)
            {
                return _updatedAtUtc;
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        _initializeLock.Wait();
        _initializeLock.Release();
        _initializeLock.Dispose();

        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        await _initializeLock.WaitAsync();
        _initializeLock.Release();
        _initializeLock.Dispose();

        GC.SuppressFinalize(this);
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (Volatile.Read(ref _initialized))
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
            _ = LoadCore(cancellationToken);
            Volatile.Write(ref _initialized, true);
        }
        finally
        {
            _initializeLock.Release();
        }
    }

    public async ValueTask<MeteoStationRuntimeSettings> LoadAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (!Volatile.Read(ref _initialized))
        {
            await InitializeAsync(cancellationToken);
            return Current;
        }

        return LoadCore(cancellationToken);
    }

    public async ValueTask ApplyAsync(MeteoStationRuntimeSettings settings, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await InitializeAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        settings = Normalize(settings);
        string valueJson = JsonSerializer.Serialize(
            settings,
            SqliteSettingsJsonContext.Default.MeteoStationRuntimeSettings
        );
        var updatedAtUtc = DateTimeOffset.UtcNow;

        using var connection = _factory.CreateOpen();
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
        command.Parameters.AddUtcIso("$updated_at_utc", updatedAtUtc);
        command.ExecuteNonQuery();

        UpdateState(settings, updatedAtUtc);
    }

    private MeteoStationRuntimeSettings Normalize(MeteoStationRuntimeSettings settings)
    {
        var defaults = MeteoStationRuntimeSettings.FromOptions(_startupOptions);
        var acquisition = settings.Acquisition is null
            ? MeteoStationRuntimeSettings.Clone(defaults.Acquisition)
            : MeteoStationRuntimeSettings.Clone(settings.Acquisition);
        var rules = settings.Rules is null
            ? MeteoStationRuntimeSettings.Clone(defaults.Rules)
            : MeteoStationRuntimeSettings.Clone(settings.Rules);
        var ui = settings.Ui is null
            ? MeteoStationRuntimeSettings.Clone(defaults.Ui)
            : MeteoStationRuntimeSettings.Clone(settings.Ui);

        return new MeteoStationRuntimeSettings
        {
            Acquisition = acquisition,
            Rules = rules,
            Ui = ui,
            Adapters = NormalizeAdapters(defaults.Adapters, settings.Adapters ?? [], acquisition.AutoDiscoverHardware),
        };
    }

    private static RuntimeAdapterSettings[] NormalizeAdapters(
        RuntimeAdapterSettings[] defaultAdapters,
        RuntimeAdapterSettings[] persistedAdapters,
        bool autoDiscoverHardware
    )
    {
        var normalizedAdapters = new List<RuntimeAdapterSettings>(
            defaultAdapters.Length + (autoDiscoverHardware ? persistedAdapters.Length : 0)
        );
        var normalizedSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var persistedAdaptersBySerial = CreatePersistedAdapterLookup(persistedAdapters);

        for (int adapterIndex = 0; adapterIndex < defaultAdapters.Length; adapterIndex++)
        {
            RuntimeAdapterSettings adapter = defaultAdapters[adapterIndex];
            persistedAdaptersBySerial.TryGetValue(adapter.Serial, out RuntimeAdapterSettings? persisted);
            normalizedAdapters.Add(
                new RuntimeAdapterSettings
                {
                    Name = string.IsNullOrWhiteSpace(persisted?.Name) ? adapter.Name : persisted.Name,
                    Serial = adapter.Serial,
                    I2cFrequencyKHz = persisted?.I2cFrequencyKHz ?? adapter.I2cFrequencyKHz,
                    PeriodMs = persisted?.PeriodMs ?? adapter.PeriodMs,
                }
            );
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                normalizedSerials.Add(adapter.Serial);
            }
        }

        if (autoDiscoverHardware)
        {
            AddPersistedDiscoveredAdapters(normalizedAdapters, persistedAdapters, normalizedSerials);
        }

        return [.. normalizedAdapters];
    }

    private static Dictionary<string, RuntimeAdapterSettings> CreatePersistedAdapterLookup(
        RuntimeAdapterSettings[] persistedAdapters
    )
    {
        var adaptersBySerial = new Dictionary<string, RuntimeAdapterSettings>(
            persistedAdapters.Length,
            StringComparer.OrdinalIgnoreCase
        );
        for (int adapterIndex = 0; adapterIndex < persistedAdapters.Length; adapterIndex++)
        {
            var adapter = persistedAdapters[adapterIndex];
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                adaptersBySerial[adapter.Serial] = adapter;
            }
        }

        return adaptersBySerial;
    }

    private static void AddPersistedDiscoveredAdapters(
        List<RuntimeAdapterSettings> normalizedAdapters,
        RuntimeAdapterSettings[] persistedAdapters,
        HashSet<string> normalizedSerials
    )
    {
        var discoveredAdapters = new List<RuntimeAdapterSettings>();
        for (int adapterIndex = persistedAdapters.Length - 1; adapterIndex >= 0; adapterIndex--)
        {
            var persistedAdapter = persistedAdapters[adapterIndex];
            if (string.IsNullOrWhiteSpace(persistedAdapter.Serial) || !normalizedSerials.Add(persistedAdapter.Serial))
            {
                continue;
            }

            discoveredAdapters.Add(
                new RuntimeAdapterSettings
                {
                    Name = persistedAdapter.Name,
                    Serial = persistedAdapter.Serial,
                    I2cFrequencyKHz = persistedAdapter.I2cFrequencyKHz,
                    PeriodMs = persistedAdapter.PeriodMs,
                }
            );
        }

        for (int adapterIndex = discoveredAdapters.Count - 1; adapterIndex >= 0; adapterIndex--)
        {
            normalizedAdapters.Add(discoveredAdapters[adapterIndex]);
        }
    }

    private MeteoStationRuntimeSettings LoadCore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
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
        UpdateState(settings, updatedAtUtc);
        return settings.Clone();
    }

    private void UpdateState(MeteoStationRuntimeSettings settings, DateTimeOffset updatedAtUtc)
    {
        lock (_stateLock)
        {
            _current = settings.Clone();
            _updatedAtUtc = updatedAtUtc;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeState) != 0, this);
}
