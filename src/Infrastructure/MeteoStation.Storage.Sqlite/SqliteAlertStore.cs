using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteAlertStore(SqliteConnectionFactory factory) : IAlertStore
{
    private readonly SqliteConnectionFactory _factory = factory;
    private readonly StringPool _pool = new();

    public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
INSERT INTO alert_events (station_id, observed_at_utc, severity, rule_name, message, value, threshold)
VALUES ($station_id, $observed_at_utc, $severity, $rule_name, $message, $value, $threshold);
"""
        );
        var parameters = command.Parameters;
        parameters.Add("$station_id", alert.StationId);
        parameters.AddUtcIso("$observed_at_utc", alert.ObservedAtUtc);
        parameters.Add("$severity", alert.Severity.ToCachedString());
        parameters.Add("$rule_name", alert.RuleName);
        parameters.Add("$message", alert.Message);
        parameters.AddOptionalDouble("$value", alert.Value);
        parameters.AddOptionalDouble("$threshold", alert.Threshold);
        command.ExecuteNonQuery();
        return ValueTask.CompletedTask;
    }

    public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedLimit = SqliteQueryLimits.Clamp(limit);
        if (boundedLimit == 0)
        {
            return ValueTask.FromResult<AlertEvent[]>([]);
        }

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
SELECT id, station_id, observed_at_utc, severity, rule_name, message, value, threshold
FROM alert_events
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
        );
        command.Parameters.Add("$limit", boundedLimit);
        return ValueTask.FromResult<AlertEvent[]>(ReadAll(command, boundedLimit, cancellationToken));
    }

    public ValueTask<AlertEvent[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedLimit = SqliteQueryLimits.Clamp(limit);
        if (boundedLimit == 0)
        {
            return ValueTask.FromResult<AlertEvent[]>([]);
        }

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            stationId is null
                ? """
SELECT id, station_id, observed_at_utc, severity, rule_name, message, value, threshold
FROM alert_events
WHERE observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
                : """
SELECT id, station_id, observed_at_utc, severity, rule_name, message, value, threshold
FROM alert_events
WHERE station_id = $station_id AND observed_at_utc >= $from AND observed_at_utc <= $to
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
        );
        if (stationId is not null)
        {
            command.Parameters.Add("$station_id", stationId);
        }
        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
        command.Parameters.Add("$limit", boundedLimit);

        return ValueTask.FromResult<AlertEvent[]>(ReadAll(command, boundedLimit, cancellationToken));
    }

    private AlertEvent[] ReadAll(SqliteCommand command, int capacity, CancellationToken cancellationToken)
    {
        var alerts = new List<AlertEvent>(capacity);
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            alerts.Add(ReadRow(reader));
        }

        return [.. alerts];
    }

    private AlertEvent ReadRow(SqliteReader reader) =>
        new(
            reader.GetInt64(0),
            reader.GetPooledString(1, _pool),
            reader.GetDateTimeOffset(2),
            EnumStringCache.ParseAlertSeverity(reader.GetPooledString(3, _pool)),
            reader.GetPooledString(4, _pool),
            reader.GetPooledString(5, _pool),
            reader.GetColumnType(6) == SqliteType.Null ? null : reader.GetDouble(6),
            reader.GetColumnType(7) == SqliteType.Null ? null : reader.GetDouble(7)
        );
}
