using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteStatusStore(SqliteConnectionFactory factory) : IStatusStore
{
    private readonly SqliteConnectionFactory _factory = factory;
    private readonly StringPool _pool = new();

    public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
        BeginImmediateTransaction(connection);
        try
        {
            SensorStatus? existingStatus = GetStatusOrNull(connection, status.StationId);
            UpsertStatus(connection, status);
            if (ShouldRecordFailureEvent(existingStatus, status))
            {
                InsertFailureEvent(connection, status);
            }

            CommitTransaction(connection);
        }
        catch
        {
            RollbackTransaction(connection);
            throw;
        }

        return ValueTask.CompletedTask;
    }

    private static void UpsertStatus(SqliteConnection connection, in SensorStatus status)
    {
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
        parameters.AddOptionalUtcIso("$last_seen_utc", status.LastSeenUtc);
        parameters.AddOptionalUtcIso("$last_success_utc", status.LastSuccessUtc);
        parameters.AddOptionalUtcIso("$last_error_utc", status.LastErrorUtc);
        parameters.AddOptionalText("$last_error", status.LastError);
        bool clearError = ShouldClearError(status);
        parameters.Add("$clear_error", clearError ? 1 : 0);
        parameters.Add("$consecutive_failures", status.ConsecutiveFailures);
        parameters.Add("$state", status.State.ToCachedString());

        command.ExecuteNonQuery();
    }

    public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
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
            list.Add(ReadStatus(reader));
        }
        return ValueTask.FromResult<SensorStatus[]>([.. list]);
    }

    private SensorStatus? GetStatusOrNull(SqliteConnection connection, string stationId)
    {
        using var command = connection.CreateCommand(
            """
SELECT station_id, adapter_serial, i2c_address, last_seen_utc, last_success_utc, last_error_utc, last_error, consecutive_failures, state
FROM sensor_status
WHERE station_id = $station_id
LIMIT 1;
"""
        );
        command.Parameters.Add("$station_id", stationId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadStatus(reader) : null;
    }

    private SensorStatus ReadStatus(SqliteReader reader) =>
        new(
            reader.GetPooledString(0, _pool),
            reader.GetPooledString(1, _pool),
            (byte)reader.GetInt(2),
            reader.GetDateTimeOffsetOrNull(3),
            reader.GetDateTimeOffsetOrNull(4),
            reader.GetDateTimeOffsetOrNull(5),
            reader.GetPooledStringOrNull(6, _pool),
            reader.GetInt(7),
            EnumStringCache.ParseSensorState(reader.GetPooledString(8, _pool))
        );

    private static bool ShouldRecordFailure(in SensorStatus status) =>
        status.ConsecutiveFailures > 0
        || !string.IsNullOrWhiteSpace(status.LastError)
        || status.State is SensorState.Degraded or SensorState.Offline or SensorState.Missing;

    private static bool ShouldRecordFailureEvent(SensorStatus? existingStatus, in SensorStatus nextStatus)
    {
        if (!ShouldRecordFailure(nextStatus))
        {
            return false;
        }

        if (existingStatus is not SensorStatus existing)
        {
            return true;
        }

        if (
            existing.State != nextStatus.State
            || existing.I2cAddress != nextStatus.I2cAddress
            || !string.Equals(existing.AdapterSerial, nextStatus.AdapterSerial, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(existing.LastError, nextStatus.LastError, StringComparison.Ordinal)
        )
        {
            return true;
        }

        return GetFailureCheckpointBucket(nextStatus.ConsecutiveFailures)
            > GetFailureCheckpointBucket(existing.ConsecutiveFailures);
    }

    private static bool ShouldClearError(in SensorStatus status) =>
        status.State is SensorState.Healthy
        && status.ConsecutiveFailures == 0
        && status.LastErrorUtc is null
        && string.IsNullOrWhiteSpace(status.LastError);

    private static int GetFailureCheckpointBucket(int consecutiveFailures) =>
        consecutiveFailures < 10 ? 0 : 1 + ((consecutiveFailures - 10) / 300);

    private static void InsertFailureEvent(SqliteConnection connection, in SensorStatus status)
    {
        using var command = connection.CreateCommand(
            """
INSERT INTO failure_events (station_id, adapter_serial, adapter_serial_search, i2c_address, observed_at_utc, state, category, category_search, message, message_search, consecutive_failures, last_success_utc)
VALUES ($station_id, $adapter_serial, $adapter_serial_search, $i2c_address, $observed_at_utc, $state, $category, $category_search, $message, $message_search, $consecutive_failures, $last_success_utc);
"""
        );
        DateTimeOffset observedAtUtc = status.LastErrorUtc ?? status.LastSeenUtc ?? DateTimeOffset.UtcNow;
        string category = ResolveFailureCategory(status);
        string message = ResolveFailureMessage(status);
        var parameters = command.Parameters;
        parameters.Add("$station_id", status.StationId);
        parameters.Add("$adapter_serial", status.AdapterSerial);
        parameters.Add("$adapter_serial_search", SqliteFailureStore.NormalizeSearchValue(status.AdapterSerial));
        parameters.Add("$i2c_address", status.I2cAddress);
        parameters.AddUtcIso("$observed_at_utc", observedAtUtc);
        parameters.Add("$state", status.State.ToCachedString());
        parameters.Add("$category", category);
        parameters.Add("$category_search", SqliteFailureStore.NormalizeSearchValue(category));
        parameters.Add("$message", message);
        parameters.Add("$message_search", SqliteFailureStore.NormalizeSearchValue(message));
        parameters.Add("$consecutive_failures", status.ConsecutiveFailures);
        parameters.AddOptionalUtcIso("$last_success_utc", status.LastSuccessUtc);

        command.ExecuteNonQuery();
    }

    private static void BeginImmediateTransaction(SqliteConnection connection) =>
        ExecuteConnectionCommand(connection, "BEGIN IMMEDIATE;");

    private static void CommitTransaction(SqliteConnection connection) =>
        ExecuteConnectionCommand(connection, "COMMIT;");

    private static void RollbackTransaction(SqliteConnection connection)
    {
        try
        {
            ExecuteConnectionCommand(connection, "ROLLBACK;");
        }
        catch { }
    }

    private static void ExecuteConnectionCommand(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand(sql);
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
                _ => "Sensor status changed.",
            }
            : status.LastError;
}
