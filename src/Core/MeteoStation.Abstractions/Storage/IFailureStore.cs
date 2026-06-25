using MeteoStation.Abstractions.Status;

namespace MeteoStation.Abstractions.Storage;

public interface IFailureStore
{
    ValueTask<FailureEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken);

    ValueTask<FailureEvent[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    );

    ValueTask<FailureEventQueryResult> QueryAsync(FailureEventQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Paged failure queries are not supported by this store.");
}

public readonly record struct FailureEventQuery(
    string? StationId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    int Skip,
    int Limit,
    SensorState? State,
    string? CategoryContains,
    string? MessageContains,
    string? AdapterSerialContains
);

public readonly record struct FailureEventQueryResult(FailureEvent[] Rows, int TotalCount);
