using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Abstractions.Storage;

public interface IReadingStore
{
    ValueTask InitializeAsync(CancellationToken cancellationToken);

    ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken);

    ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken);

    ValueTask<ProcessedWeatherReading?> GetLatestAsync(string stationId, CancellationToken cancellationToken);

    ValueTask<ProcessedWeatherReading[]> QueryAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int limit,
        CancellationToken cancellationToken
    );

    ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
        string stationId,
        DateTimeOffset targetTime,
        TimeSpan maxDifference,
        CancellationToken cancellationToken
    );
}
