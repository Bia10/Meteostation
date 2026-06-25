using System;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteSchemaInitializer(SqliteConnectionFactory factory) : IDisposable
{
    private static readonly string[] SchemaStatements = CreateSchemaStatements();
    private readonly SemaphoreSlim _initializeLock = new(1, 1);
    private int _disposeState;
    private bool _initialized;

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
            ThrowIfDisposed();
            if (_initialized)
            {
                return;
            }

            using var connection = factory.CreateOpen();

            var columnState = GetWeatherReadingsColumnState(connection);
            if (WeatherReadingsTableExists(connection))
            {
                AddColumnIfMissing(
                    connection,
                    columnState.HasGasScoreColumn,
                    "ALTER TABLE weather_readings ADD COLUMN gas_score_percent REAL NOT NULL DEFAULT 0.0;"
                );
                AddColumnIfMissing(
                    connection,
                    columnState.HasElevationColumn,
                    "ALTER TABLE weather_readings ADD COLUMN elevation_m REAL NULL;"
                );
            }

            foreach (var statement in SchemaStatements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var command = connection.CreateCommand(statement);
                command.ExecuteNonQuery();
            }

            Volatile.Write(ref _initialized, true);
        }
        finally
        {
            _initializeLock.Release();
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeState) != 0, this);

    private static string[] CreateSchemaStatements()
    {
        var statements = Schema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int statementIndex = 0; statementIndex < statements.Length; statementIndex++)
        {
            statements[statementIndex] += ";";
        }

        return statements;
    }

    private static (bool HasGasScoreColumn, bool HasElevationColumn) GetWeatherReadingsColumnState(
        SqliteConnection connection
    )
    {
        bool hasGasScoreColumn = false;
        bool hasElevationColumn = false;
        using var checkCommand = connection.CreateCommand("PRAGMA table_info(weather_readings);");
        using var reader = checkCommand.ExecuteReader();
        while (reader.Read())
        {
            string columnName = reader.GetString(1);
            if (columnName.Equals("gas_score_percent", StringComparison.OrdinalIgnoreCase))
            {
                hasGasScoreColumn = true;
            }
            else if (columnName.Equals("elevation_m", StringComparison.OrdinalIgnoreCase))
            {
                hasElevationColumn = true;
            }
        }

        return (hasGasScoreColumn, hasElevationColumn);
    }

    private static bool WeatherReadingsTableExists(SqliteConnection connection)
    {
        using var checkTableCommand = connection.CreateCommand(
            "SELECT name FROM sqlite_master WHERE type='table' AND name='weather_readings';"
        );
        using var reader = checkTableCommand.ExecuteReader();
        return reader.Read();
    }

    private static void AddColumnIfMissing(SqliteConnection connection, bool columnExists, string alterTableStatement)
    {
        if (columnExists)
        {
            return;
        }

        using var alterCommand = connection.CreateCommand(alterTableStatement);
        alterCommand.ExecuteNonQuery();
    }

    public const string Schema = """
CREATE TABLE IF NOT EXISTS weather_readings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    location TEXT NOT NULL,
    elevation_m REAL NULL,
    adapter_serial TEXT NOT NULL,
    adapter_name TEXT NOT NULL,
    sensor_kind TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    observed_at_utc TEXT NOT NULL,
    sample_index INTEGER NOT NULL,
    temperature_c REAL NOT NULL,
    humidity_percent REAL NOT NULL,
    pressure_hpa REAL NOT NULL,
    gas_resistance_ohms REAL NOT NULL,
    dew_point_c REAL NOT NULL,
    absolute_humidity_g_m3 REAL NOT NULL,
    gas_score_percent REAL NOT NULL DEFAULT 0.0,
    pressure_trend_hpa_1h REAL NULL,
    read_duration_ms REAL NOT NULL,
    fields INTEGER NOT NULL,
    is_warmup INTEGER NOT NULL,
    quality TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_weather_readings_station_time ON weather_readings(station_id, observed_at_utc);
CREATE INDEX IF NOT EXISTS ix_weather_readings_time ON weather_readings(observed_at_utc);
CREATE TABLE IF NOT EXISTS alert_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    observed_at_utc TEXT NOT NULL,
    severity TEXT NOT NULL,
    rule_name TEXT NOT NULL,
    message TEXT NOT NULL,
    value REAL NULL,
    threshold REAL NULL
);
CREATE INDEX IF NOT EXISTS ix_alert_events_station_time ON alert_events(station_id, observed_at_utc);
CREATE INDEX IF NOT EXISTS ix_alert_events_time ON alert_events(observed_at_utc);
CREATE TABLE IF NOT EXISTS sensor_status (
    station_id TEXT PRIMARY KEY,
    adapter_serial TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    last_seen_utc TEXT NULL,
    last_success_utc TEXT NULL,
    last_error_utc TEXT NULL,
    last_error TEXT NULL,
    consecutive_failures INTEGER NOT NULL,
    state TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS failure_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    adapter_serial TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    observed_at_utc TEXT NOT NULL,
    state TEXT NOT NULL,
    category TEXT NOT NULL,
    message TEXT NOT NULL,
    consecutive_failures INTEGER NOT NULL,
    last_success_utc TEXT NULL
);
CREATE INDEX IF NOT EXISTS ix_failure_events_station_time ON failure_events(station_id, observed_at_utc);
CREATE INDEX IF NOT EXISTS ix_failure_events_time ON failure_events(observed_at_utc);
CREATE TABLE IF NOT EXISTS app_settings (
    key TEXT PRIMARY KEY,
    value_json TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
);
""";
}
