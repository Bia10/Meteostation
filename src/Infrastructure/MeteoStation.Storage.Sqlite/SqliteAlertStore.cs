using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteAlertStore : IAlertStore
{
    private readonly SqliteConnectionFactory _factory;
    private readonly StringPool _pool = new();

    public SqliteAlertStore(SqliteConnectionFactory factory) => _factory = factory;

    public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
INSERT INTO alert_events (station_id, observed_at_utc, severity, rule_name, message, value, threshold)
VALUES ($station_id, $observed_at_utc, $severity, $rule_name, $message, $value, $threshold);
"""
        );
        var parameters = command.Parameters;
        parameters.Add("$station_id", alert.StationId);
        parameters.Add("$observed_at_utc", alert.ObservedAtUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        parameters.Add("$severity", alert.Severity.ToCachedString());
        parameters.Add("$rule_name", alert.RuleName);
        parameters.Add("$message", alert.Message);
        if (alert.Value is not null)
        {
            parameters.Add("$value", alert.Value.Value);
        }
        if (alert.Threshold is not null)
        {
            parameters.Add("$threshold", alert.Threshold.Value);
        }
        command.ExecuteNonQuery();
        return ValueTask.CompletedTask;
    }

    public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
        using var command = connection.CreateCommand(
            """
SELECT id, station_id, observed_at_utc, severity, rule_name, message, value, threshold
FROM alert_events
ORDER BY observed_at_utc DESC
LIMIT $limit;
"""
        );
        command.Parameters.Add("$limit", limit);
        List<AlertEvent> alerts = new(limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            alerts.Add(
                new AlertEvent(
                    reader.GetInt64(0),
                    reader.GetPooledString(1, _pool),
                    reader.GetDateTimeOffset(2),
                    EnumStringCache.ParseAlertSeverity(reader.GetPooledString(3, _pool)),
                    reader.GetPooledString(4, _pool),
                    reader.GetPooledString(5, _pool),
                    reader.GetColumnType(6) == SqliteType.Null ? null : reader.GetDouble(6),
                    reader.GetColumnType(7) == SqliteType.Null ? null : reader.GetDouble(7)
                )
            );
        }
        return ValueTask.FromResult<AlertEvent[]>([.. alerts]);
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

        using var connection = _factory.Create();
        connection.OpenAndConfigure();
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
        command.Parameters.Add("$from", fromUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.Add("$to", toUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.Add("$limit", limit);

        List<AlertEvent> alerts = new(limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            alerts.Add(
                new AlertEvent(
                    reader.GetInt64(0),
                    reader.GetPooledString(1, _pool),
                    reader.GetDateTimeOffset(2),
                    EnumStringCache.ParseAlertSeverity(reader.GetPooledString(3, _pool)),
                    reader.GetPooledString(4, _pool),
                    reader.GetPooledString(5, _pool),
                    reader.GetColumnType(6) == SqliteType.Null ? null : reader.GetDouble(6),
                    reader.GetColumnType(7) == SqliteType.Null ? null : reader.GetDouble(7)
                )
            );
        }

        return ValueTask.FromResult<AlertEvent[]>([.. alerts]);
    }
}
