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
    last_error_utc = COALESCE($last_error_utc, last_error_utc),
    last_error = COALESCE($last_error, last_error),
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
        parameters.Add("$consecutive_failures", status.ConsecutiveFailures);
        parameters.Add("$state", status.State.ToCachedString());

        command.ExecuteNonQuery();
        return ValueTask.CompletedTask;
    }

    public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken)
    {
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
}
