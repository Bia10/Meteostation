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
}
