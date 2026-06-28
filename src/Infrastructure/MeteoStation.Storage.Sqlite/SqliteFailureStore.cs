using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;

namespace MeteoStation.Storage.Sqlite;

public sealed class SqliteFailureStore(SqliteConnectionFactory factory) : IFailureStore
{
    private readonly SqliteConnectionFactory _factory = factory;
    private readonly StringPool _pool = new();

    public ValueTask<FailureEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedLimit = SqliteQueryLimits.Clamp(limit);
        if (boundedLimit == 0)
        {
            return ValueTask.FromResult<FailureEvent[]>([]);
        }

        using var connection = _factory.CreateOpen();
        using var command = connection.CreateCommand(
            """
SELECT id, station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc
FROM failure_events
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit;
"""
        );
        command.Parameters.Add("$limit", boundedLimit);
        return ValueTask.FromResult<FailureEvent[]>(ReadAll(command, boundedLimit, cancellationToken));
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

        int boundedLimit = SqliteQueryLimits.Clamp(limit);
        if (boundedLimit == 0)
        {
            return ValueTask.FromResult<FailureEvent[]>([]);
        }

        using var connection = _factory.CreateOpen();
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

        command.Parameters.AddUtcIso("$from", fromUtc);
        command.Parameters.AddUtcIso("$to", toUtc);
        command.Parameters.Add("$limit", boundedLimit);

        return ValueTask.FromResult<FailureEvent[]>(ReadAll(command, boundedLimit, cancellationToken));
    }

    public ValueTask<FailureEventQueryResult> QueryAsync(FailureEventQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int boundedSkip = Math.Max(0, query.Skip);
        int boundedLimit = SqliteQueryLimits.Clamp(query.Limit);
        string whereClause = BuildFailureWhereClause(in query);

        using var connection = _factory.CreateOpen();
        using var countCommand = connection.CreateCommand(
            string.Create(CultureInfo.InvariantCulture, $"SELECT COUNT(*) FROM failure_events {whereClause};")
        );
        AddFailureQueryParameters(countCommand, in query);
        int totalCount = ReadCount(countCommand, cancellationToken);
        if (totalCount == 0 || boundedLimit == 0)
        {
            return ValueTask.FromResult(new FailureEventQueryResult([], totalCount));
        }

        using var queryCommand = connection.CreateCommand(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
SELECT id, station_id, adapter_serial, i2c_address, observed_at_utc, state, category, message, consecutive_failures, last_success_utc
FROM failure_events
{whereClause}
ORDER BY observed_at_utc DESC, id DESC
LIMIT $limit OFFSET $skip;
"""
            )
        );
        AddFailureQueryParameters(queryCommand, in query);
        queryCommand.Parameters.Add("$limit", boundedLimit);
        queryCommand.Parameters.Add("$skip", boundedSkip);

        var rows = ReadAll(queryCommand, Math.Min(boundedLimit, totalCount), cancellationToken);
        return ValueTask.FromResult(new FailureEventQueryResult(rows, totalCount));
    }

    private FailureEvent[] ReadAll(SqliteCommand command, int capacity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        var failures = capacity > 0 ? new FailureEvent[capacity] : [];
        int count = 0;

        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            SqliteReadBuffer.EnsureCapacity(ref failures, count);
            failures[count++] = ReadRow(reader);
        }

        return SqliteReadBuffer.Trim(failures, count);
    }

    private static int ReadCount(SqliteCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = command.ExecuteReader();
        return reader.Read() ? reader.GetInt(0) : 0;
    }

    private static string BuildFailureWhereClause(in FailureEventQuery query)
    {
        var where = new StringBuilder("WHERE ");
        if (HasStationFilter(query.StationId))
        {
            where.Append("station_id = $station_id AND ");
        }

        where.Append("observed_at_utc >= $from AND observed_at_utc <= $to");
        if (query.State is not null)
        {
            where.Append(" AND state = $state");
        }

        if (HasTextFilter(query.CategoryContains))
        {
            where.Append(" AND instr(category_search, $category_contains) > 0");
        }

        if (HasTextFilter(query.MessageContains))
        {
            where.Append(" AND instr(message_search, $message_contains) > 0");
        }

        if (HasTextFilter(query.AdapterSerialContains))
        {
            where.Append(" AND instr(adapter_serial_search, $adapter_serial_contains) > 0");
        }

        return where.ToString();
    }

    private static void AddFailureQueryParameters(SqliteCommand command, in FailureEventQuery query)
    {
        var parameters = command.Parameters;
        if (HasStationFilter(query.StationId))
        {
            parameters.Add("$station_id", query.StationId!);
        }

        parameters.AddUtcIso("$from", query.FromUtc);
        parameters.AddUtcIso("$to", query.ToUtc);
        if (query.State is SensorState state)
        {
            parameters.Add("$state", state.ToCachedString());
        }

        if (NormalizeTextFilter(query.CategoryContains) is string categoryContains)
        {
            parameters.Add("$category_contains", categoryContains);
        }

        if (NormalizeTextFilter(query.MessageContains) is string messageContains)
        {
            parameters.Add("$message_contains", messageContains);
        }

        if (NormalizeTextFilter(query.AdapterSerialContains) is string adapterSerialContains)
        {
            parameters.Add("$adapter_serial_contains", adapterSerialContains);
        }
    }

    private static bool HasStationFilter(string? stationId) => !string.IsNullOrWhiteSpace(stationId);

    private static bool HasTextFilter(string? value) => NormalizeTextFilter(value) is not null;

    private static string? NormalizeTextFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : NormalizeSearchValue(value.Trim());

    internal static string NormalizeSearchValue(string value) => value.ToLowerInvariant();

    private FailureEvent ReadRow(SqliteReader reader) =>
        new(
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
        );
}
