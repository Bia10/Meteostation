using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class StationDetailQueryTests
{
    [Test]
    public async Task LoadAsync_ShouldNormalizeVisibleChartAliases(CancellationToken cancellationToken)
    {
        var store = new InMemoryReadingStore([
            CreateReading(ReadingFieldFlags.Temperature | ReadingFieldFlags.Pressure),
        ]);

        var view = await StationDetailQuery.LoadAsync(
            "station1",
            range: null,
            timeAmount: null,
            timeUnit: null,
            chartMetric: "gas_score",
            scale: null,
            timeScale: null,
            yMin: null,
            yMax: null,
            tab: StationDetailTabs.Charts,
            store,
            cancellationToken
        );

        await Assert.That(view).IsNotNull();
        await Assert.That(view!.ChartMetric).IsEqualTo("gas_score_percent");
    }

    [Test]
    public async Task LoadAsync_ShouldNotCalculatePressureDerivedContext_WhenPressureIsMissing(
        CancellationToken cancellationToken
    )
    {
        var store = new InMemoryReadingStore([
            CreateReading(ReadingFieldFlags.Temperature | ReadingFieldFlags.Humidity),
        ]);

        var view = await StationDetailQuery.LoadAsync(
            "station1",
            range: null,
            timeAmount: null,
            timeUnit: null,
            chartMetric: null,
            scale: null,
            timeScale: null,
            yMin: null,
            yMax: null,
            tab: StationDetailTabs.Details,
            store,
            cancellationToken
        );

        await Assert.That(view).IsNotNull();
        await Assert.That(view!.ContextMetrics.SeaLevelPressureHPa).IsNull();
        await Assert.That(view.ContextMetrics.PressureAnomalyHPa).IsNull();
    }

    private static ProcessedWeatherReading CreateReading(ReadingFieldFlags fields)
    {
        var endpoint = new SensorEndpoint(
            "station1",
            "lab",
            250.0,
            "adapter1",
            "adapter",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );

        return new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            22.5,
            45.0,
            1013.25,
            50_000.0,
            10.0,
            8.0,
            82.0,
            null,
            fields,
            ReadingQuality.Good,
            false,
            2.0
        );
    }

    private sealed class InMemoryReadingStore(ProcessedWeatherReading[] readings) : IReadingStore
    {
        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(readings);

        public ValueTask<ProcessedWeatherReading?> GetLatestAsync(string stationId, CancellationToken cancellationToken)
        {
            for (int readingIndex = 0; readingIndex < readings.Length; readingIndex++)
            {
                if (
                    string.Equals(
                        readings[readingIndex].Endpoint.StationId,
                        stationId,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    return ValueTask.FromResult<ProcessedWeatherReading?>(readings[readingIndex]);
                }
            }

            return ValueTask.FromResult<ProcessedWeatherReading?>(null);
        }

        public ValueTask<ProcessedWeatherReading[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult(readings);

        public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
            string stationId,
            DateTimeOffset targetTime,
            TimeSpan maxDifference,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
    }
}
