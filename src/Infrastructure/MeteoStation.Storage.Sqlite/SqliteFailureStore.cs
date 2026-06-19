using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteFailureStore : IFailureStore
{
    private readonly SqliteConnectionFactory _factory;
    private readonly StringPool _pool = new();

    public SqliteFailureStore(SqliteConnectionFactory factory) => _factory = factory;

    public ValueTask<FailureEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
SELECT id, station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc
FROM failure_events
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit;
"""
        );
        command.Parameters.Add("$limit", limit);
        List<FailureEvent> failures = new(limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            failures.Add(
                new FailureEvent(
                    reader.GetInt64(0),
                    reader.GetPooledString(1, _pool),
                    reader.GetPooledString(2, _pool),
                    (byte)reader.GetInt(3),
                    reader.GetDateTimeOffset(4),
                    EnumStringCache.ParseSensorState(reader.GetPooledString(5, _pool)),
                    reader.GetPooledString(6, _pool),
                    reader.GetPooledString(7, _pool),
                    reader.GetInt(8),
                    reader.GetDateTimeOffsetOrNull(9)
                )
            );
        }

        return ValueTask.FromResult<FailureEvent[]>([.. failures]);
    }

    public ValueTask<FailureEvent[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            stationId is null
                ? """
SELECT id, station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc
FROM failure_events
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit;
"""
                : """
SELECT id, station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc
FROM failure_events
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit;
"""
        );
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }

        command.Parameters.Add("$from", fromUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.Add("$to", toUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.Add("$limit", limit);

        List<FailureEvent> failures = new(limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            failures.Add(
                new FailureEvent(
                    reader.GetInt64(0),
                    reader.GetPooledString(1, _pool),
                    reader.GetPooledString(2, _pool),
                    (byte)reader.GetInt(3),
                    reader.GetDateTimeOffset(4),
                    EnumStringCache.ParseSensorState(reader.GetPooledString(5, _pool)),
                    reader.GetPooledString(6, _pool),
                    reader.GetPooledString(7, _pool),
                    reader.GetInt(8),
                    reader.GetDateTimeOffsetOrNull(9)
                )
            );
        }

        return ValueTask.FromResult<FailureEvent[]>([.. failures]);
    }
}
