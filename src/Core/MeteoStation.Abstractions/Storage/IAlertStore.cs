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
}
