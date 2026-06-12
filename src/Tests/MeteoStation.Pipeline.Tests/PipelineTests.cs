using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Pipeline;
using MeteoStation.Storage.Jsonl;
using Microsoft.Extensions.Logging.Abstractions;

namespace MeteoStation.Pipeline.Tests;

public class PipelineTests
{
    private class FakeReadingStore : IReadingStore
    {
        public List<ProcessedWeatherReading> Appended { get; } = new();

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            Appended.Add(reading);
            return ValueTask.CompletedTask;
        }

        public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Array.Empty<ProcessedWeatherReading>());

        public ValueTask<ProcessedWeatherReading?> GetLatestAsync(
            string stationId,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<ProcessedWeatherReading?>(null);

        public ValueTask<ProcessedWeatherReading[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult(Array.Empty<ProcessedWeatherReading>());

        public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
            string stationId,
            DateTimeOffset targetTime,
            TimeSpan maxDifference,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
    }

    private class FakeAlertStore : IAlertStore
    {
        public List<AlertEvent> Appended { get; } = new();

        public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken)
        {
            Appended.Add(alert);
            return ValueTask.CompletedTask;
        }

        public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Array.Empty<AlertEvent>());
    }

    private class FakeFallbackWriter : IFallbackReadingStore
    {
        public List<ProcessedWeatherReading> Appended { get; } = new();

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            Appended.Add(reading);
            return ValueTask.CompletedTask;
        }
    }

    [Test]
    public async Task Pipeline_ShouldEnrichAndAppend_WhenReadingIsProcessed()
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint("station1", "loc", "123", "name", 0x76, SensorKind.Bme680);
        var raw = new RawBme680Reading(
            DateTimeOffset.UtcNow,
            25.0,
            45.0,
            1013.25,
            50000,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            12.5
        );

        // Act
        await pipeline.ProcessAsync(endpoint, raw, 1, false, CancellationToken.None);

        // Assert
        await Assert.That(readings.Appended).Count().IsEqualTo(1);
        var processed = readings.Appended[0];
        await Assert.That(processed.Endpoint.StationId).IsEqualTo("station1");
        await Assert.That(processed.TemperatureC).IsEqualTo(25.0);
        await Assert.That(processed.HumidityPercent).IsEqualTo(45.0);
        await Assert.That(processed.PressureHPa).IsEqualTo(1013.25);
        await Assert.That(processed.Quality).IsEqualTo(ReadingQuality.Good);
    }
}
