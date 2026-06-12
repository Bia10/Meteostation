using System;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteSchemaInitializer
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteSchemaInitializer(SqliteConnectionFactory factory) => _factory = factory;

    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        using var connection = _factory.Create();
        connection.OpenAndConfigure();

        bool hasGasScoreColumn = false;
        using (var checkCommand = connection.CreateCommand("PRAGMA table_info(weather_readings);"))
        {
            using var reader = checkCommand.ExecuteReader();
            while (reader.Read())
            {
                string columnName = reader.GetString(1);
                if (columnName.Equals("gas_score_percent", StringComparison.OrdinalIgnoreCase))
                {
                    hasGasScoreColumn = true;
                    break;
                }
            }
        }

        if (!hasGasScoreColumn)
        {
            bool tableExists = false;
            using (
                var checkTableCmd = connection.CreateCommand(
                    "SELECT name FROM sqlite_master WHERE type='table' AND name='weather_readings';"
                )
            )
            {
                using var reader = checkTableCmd.ExecuteReader();
                tableExists = reader.Read();
            }

            if (tableExists)
            {
                using (
                    var alterCommand = connection.CreateCommand(
                        "ALTER TABLE weather_readings ADD COLUMN gas_score_percent REAL NOT NULL DEFAULT 0.0;"
                    )
                )
                {
                    alterCommand.ExecuteNonQuery();
                }
            }
        }

        var statements = Schema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var statement in statements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (var command = connection.CreateCommand(statement + ";"))
            {
                command.ExecuteNonQuery();
            }
        }

        return ValueTask.CompletedTask;
    }

    public const string Schema = """
CREATE TABLE IF NOT EXISTS weather_readings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    location TEXT NOT NULL,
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
""";
}
