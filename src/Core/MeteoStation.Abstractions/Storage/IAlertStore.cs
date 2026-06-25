using MeteoStation.Abstractions.Rules;

namespace MeteoStation.Abstractions.Storage;

public interface IAlertStore
{
    ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken);

    ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken);

    ValueTask<AlertEvent[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    );

    ValueTask<AlertEventQueryResult> QueryAsync(AlertEventQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Paged alert queries are not supported by this store.");
}

public readonly record struct AlertEventQuery(
    string? StationId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    int Skip,
    int Limit,
    AlertSeverity? Severity,
    string? RuleContains,
    string? MessageContains
);

public readonly record struct AlertEventQueryResult(AlertEvent[] Rows, int TotalCount);
