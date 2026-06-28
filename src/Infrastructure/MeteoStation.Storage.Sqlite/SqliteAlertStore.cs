using System;
using System.Globalization;
using System.Text;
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
INSERT INTO alert_events (station_id, observed_at_utc, severity, rule_name, rule_name_search, message, message_search, value, threshold)
VALUES ($station_id, $observed_at_utc, $severity, $rule_name, $rule_name_search, $message, $message_search, $value, $threshold);
"""
        );
        var parameters = command.Parameters;
        parameters.Add("$station_id", alert.StationId);
        parameters.AddUtcIso("$observed_at_utc", alert.ObservedAtUtc);
        parameters.Add("$severity", alert.Severity.ToCachedString());
        parameters.Add("$rule_name", alert.RuleName);
        parameters.Add("$rule_name_search", NormalizeSearchValue(alert.RuleName));
        parameters.Add("$message", alert.Message);
        parameters.Add("$message_search", NormalizeSearchValue(alert.Message));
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

    public ValueTask<AlertEventQueryResult> QueryAsync(AlertEventQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedSkip = Math.Max(0, query.Skip);
        int boundedLimit = SqliteQueryLimits.Clamp(query.Limit);
        string whereClause = BuildAlertWhereClause(in query);

        using var connection = _factory.CreateOpen();
        using var countCommand = connection.CreateCommand(
            string.Create(CultureInfo.InvariantCulture, $"SELECT COUNT(*) FROM alert_events {whereClause};")
        );
        AddAlertQueryParameters(countCommand, in query);
        int totalCount = ReadCount(countCommand, cancellationToken);
        if (totalCount == 0 || boundedLimit == 0)
        {
            return ValueTask.FromResult(new AlertEventQueryResult([], totalCount));
        }

        using var queryCommand = connection.CreateCommand(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
SELECT id, station_id, observed_at_utc, severity, rule_name, message, value, threshold
FROM alert_events
{whereClause}
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit OFFSET $skip;
"""
            )
        );
        AddAlertQueryParameters(queryCommand, in query);
        queryCommand.Parameters.Add("$limit", boundedLimit);
        queryCommand.Parameters.Add("$skip", boundedSkip);

        var rows = ReadAll(queryCommand, Math.Min(boundedLimit, totalCount), cancellationToken);
        return ValueTask.FromResult(new AlertEventQueryResult(rows, totalCount));
    }

    private AlertEvent[] ReadAll(SqliteCommand command, int capacity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        var alerts = capacity > 0 ? new AlertEvent[capacity] : [];
        int count = 0;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            SqliteReadBuffer.EnsureCapacity(ref alerts, count);
            alerts[count++] = ReadRow(reader);
        }

        return SqliteReadBuffer.Trim(alerts, count);
    }

    private static int ReadCount(SqliteCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt(0) : 0;
    }

    private static string BuildAlertWhereClause(in AlertEventQuery query)
    {
        var where = new StringBuilder("WHERE ");
        if (HasStationFilter(query.StationId))
        {
            where.Append("station_id = $station_id AND ");
        }

        where.Append("observed_at_utc >= $from AND observed_at_utc <= $to");
        if (query.Severity is not null)
        {
            where.Append(" AND severity = $severity");
        }

        if (HasTextFilter(query.RuleContains))
        {
            where.Append(" AND instr(rule_name_search, $rule_contains) > 0");
        }

        if (HasTextFilter(query.MessageContains))
        {
            where.Append(" AND instr(message_search, $message_contains) > 0");
        }

        return where.ToString();
    }

    private static void AddAlertQueryParameters(SqliteCommand command, in AlertEventQuery query)
    {
        var parameters = command.Parameters;
        if (HasStationFilter(query.StationId))
        {
            parameters.Add("$station_id", query.StationId!);
        }

        parameters.AddUtcIso("$from", query.FromUtc);
        parameters.AddUtcIso("$to", query.ToUtc);
        if (query.Severity is AlertSeverity severity)
        {
            parameters.Add("$severity", severity.ToCachedString());
        }

        if (NormalizeTextFilter(query.RuleContains) is string ruleContains)
        {
            parameters.Add("$rule_contains", ruleContains);
        }

        if (NormalizeTextFilter(query.MessageContains) is string messageContains)
        {
            parameters.Add("$message_contains", messageContains);
        }
    }

    private static bool HasStationFilter(string? stationId) => !string.IsNullOrWhiteSpace(stationId);

    private static bool HasTextFilter(string? value) => NormalizeTextFilter(value) is not null;

    private static string? NormalizeTextFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : NormalizeSearchValue(value.Trim());

    private static string NormalizeSearchValue(string value) => value.ToLowerInvariant();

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
