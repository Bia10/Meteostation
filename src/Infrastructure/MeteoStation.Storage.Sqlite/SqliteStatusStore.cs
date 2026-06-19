using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteStatusStore : IStatusStore
{
    private readonly SqliteConnectionFactory _factory;
    private readonly StringPool _pool = new();

    public SqliteStatusStore(SqliteConnectionFactory factory) => _factory = factory;

    public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
INSERT INTO sensor_status (station_id, adapter_serial, i2c_address, last_seen_utc, last_success_utc, last_error_utc, last_error, consecutive_failures, state)
VALUES ($station_id, $adapter_serial, $i2c_address, $last_seen_utc, $last_success_utc, $last_error_utc, $last_error, $consecutive_failures, $state)
ON CONFLICT(station_id) DO UPDATE SET
    adapter_serial = $adapter_serial,
    i2c_address = $i2c_address,
    last_seen_utc = COALESCE($last_seen_utc, last_seen_utc),
    last_success_utc = COALESCE($last_success_utc, last_success_utc),
    last_error_utc = CASE WHEN $clear_error = 1 THEN NULL ELSE COALESCE($last_error_utc, last_error_utc) END,
    last_error = CASE WHEN $clear_error = 1 THEN NULL ELSE COALESCE($last_error, last_error) END,
    consecutive_failures = $consecutive_failures,
    state = $state;
"""
        );
        var parameters = command.Parameters;
        parameters.Add("$station_id", status.StationId);
        parameters.Add("$adapter_serial", status.AdapterSerial);
        parameters.Add("$i2c_address", status.I2cAddress);
        if (status.LastSeenUtc is not null)
        {
            parameters.Add(
                "$last_seen_utc",
                status.LastSeenUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            );
        }
        if (status.LastSuccessUtc is not null)
        {
            parameters.Add(
                "$last_success_utc",
                status.LastSuccessUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            );
        }
        if (status.LastErrorUtc is not null)
        {
            parameters.Add(
                "$last_error_utc",
                status.LastErrorUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            );
        }
        if (status.LastError is not null)
        {
            parameters.Add("$last_error", status.LastError);
        }
        parameters.Add("$clear_error", ShouldClearError(status) ? 1 : 0);
        parameters.Add("$consecutive_failures", status.ConsecutiveFailures);
        parameters.Add("$state", status.State.ToCachedString());

        command.ExecuteNonQuery();
        if (ShouldRecordFailure(status))
        {
            InsertFailureEvent(connection, status);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
SELECT station_id, adapter_serial, i2c_address, last_seen_utc, last_success_utc, last_error_utc, last_error, consecutive_failures, state
FROM sensor_status
ORDER BY station_id;
"""
        );
        var list = new List<SensorStatus>(10);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            list.Add(
                new SensorStatus(
                    reader.GetPooledString(0, _pool),
                    reader.GetPooledString(1, _pool),
                    (byte)reader.GetInt(2),
                    reader.GetDateTimeOffsetOrNull(3),
                    reader.GetDateTimeOffsetOrNull(4),
                    reader.GetDateTimeOffsetOrNull(5),
                    reader.GetPooledStringOrNull(6, _pool),
                    reader.GetInt(7),
                    EnumStringCache.ParseSensorState(reader.GetPooledString(8, _pool))
                )
            );
        }
        return ValueTask.FromResult<SensorStatus[]>([.. list]);
    }

    private static bool ShouldRecordFailure(in SensorStatus status) =>
        status.ConsecutiveFailures > 0
        || !string.IsNullOrWhiteSpace(status.LastError)
        || status.State is SensorState.Degraded or SensorState.Offline or SensorState.Missing;

    private static bool ShouldClearError(in SensorStatus status) =>
        status.State is SensorState.Healthy
        && status.ConsecutiveFailures == 0
        && status.LastErrorUtc is null
        && string.IsNullOrWhiteSpace(status.LastError);

    private static void InsertFailureEvent(SqliteConnection connection, in SensorStatus status)
    {
        using var command = connection.CreateCommand(
            """
INSERT INTO failure_events (station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc)
VALUES ($station_id, $adapter_serial, $i2c_address, $observed_at_utc, $state, $category, $message, $consecutive_failures, $last_success_utc);
"""
        );
        DateTimeOffset observedAtUtc = status.LastErrorUtc ?? status.LastSeenUtc ?? DateTimeOffset.UtcNow;
        var parameters = command.Parameters;
        parameters.Add("$station_id", status.StationId);
        parameters.Add("$adapter_serial", status.AdapterSerial);
        parameters.Add("$i2c_address", status.I2cAddress);
        parameters.Add("$observed_at_utc", observedAtUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        parameters.Add("$state", status.State.ToCachedString());
        parameters.Add("$category", ResolveFailureCategory(status));
        parameters.Add("$message", ResolveFailureMessage(status));
        parameters.Add("$consecutive_failures", status.ConsecutiveFailures);
        if (status.LastSuccessUtc is not null)
        {
            parameters.Add(
                "$last_success_utc",
                status.LastSuccessUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
            );
        }

        command.ExecuteNonQuery();
    }

    private static string ResolveFailureCategory(in SensorStatus status)
    {
        if (status.State == SensorState.Missing)
        {
            return "Sensor detection";
        }

        if (status.State == SensorState.Offline)
        {
            return "Offline watchdog";
        }

        if (status.LastError is { } message)
        {
            if (
                message.Contains("I2C", StringComparison.OrdinalIgnoreCase)
                || message.Contains("bus", StringComparison.OrdinalIgnoreCase)
                || message.Contains("detected", StringComparison.OrdinalIgnoreCase)
            )
            {
                return "I2C bus";
            }

            if (message.Contains("read", StringComparison.OrdinalIgnoreCase))
            {
                return "Sensor read";
            }
        }

        return status.State == SensorState.Degraded ? "Degraded readings" : "Sensor status";
    }

    private static string ResolveFailureMessage(in SensorStatus status) =>
        string.IsNullOrWhiteSpace(status.LastError)
            ? status.State switch
            {
                SensorState.Missing => "Sensor was not detected on the configured I2C address.",
                SensorState.Offline => "No recent successful reading was recorded for this station.",
                SensorState.Degraded => "Station is reporting degraded readings.",
                _ => status.State.ToString(),
            }
            : status.LastError;
}
