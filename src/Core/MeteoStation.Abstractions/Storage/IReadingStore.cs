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

    ValueTask<ProcessedWeatherReading[]> QueryChartAsync(
        string? stationId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        int targetSamples,
        CancellationToken cancellationToken
    ) => QueryAsync(stationId, fromUtc, toUtc, targetSamples, cancellationToken);

    ValueTask<ReadingQueryResult> QueryAsync(ReadingQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Paged reading queries are not supported by this store.");

    ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
        string stationId,
        DateTimeOffset targetTime,
        TimeSpan maxDifference,
        CancellationToken cancellationToken
    );
}

public readonly record struct ReadingQuery(
    string? StationId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    int Skip,
    int Limit,
    ReadingQuality? Quality,
    double? MinTemperatureC,
    double? MaxTemperatureC,
    double? MinHumidityPercent,
    double? MaxHumidityPercent,
    double? MinPressureHPa,
    double? MaxPressureHPa,
    double? MinGasResistanceOhms,
    double? MaxGasResistanceOhms
);

public readonly record struct ReadingQueryResult(ProcessedWeatherReading[] Rows, int TotalCount);
