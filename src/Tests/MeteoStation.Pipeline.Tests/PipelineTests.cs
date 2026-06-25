using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Meteorology;
using MeteoStation.Pipeline;
using MeteoStation.Storage.Jsonl;
using Microsoft.Extensions.Logging.Abstractions;

namespace MeteoStation.Pipeline.Tests;

public class PipelineTests
{
    private class FakeReadingStore : IReadingStore
    {
        public List<ProcessedWeatherReading> Appended { get; } = new();
        public bool FailAppend { get; set; }
        public bool FailClosestPressureRead { get; set; }

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            if (FailAppend)
            {
                throw new InvalidOperationException("Append failed.");
            }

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
        )
        {
            if (FailClosestPressureRead)
            {
                throw new InvalidOperationException("Closest pressure lookup failed.");
            }

            return ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
        }
    }

    private class FakeAlertStore : IAlertStore
    {
        public List<AlertEvent> Appended { get; } = new();
        public int FailAppendsRemaining { get; set; }

        public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken)
        {
            if (FailAppendsRemaining > 0)
            {
                FailAppendsRemaining--;
                throw new InvalidOperationException("Alert append failed.");
            }

            Appended.Add(alert);
            return ValueTask.CompletedTask;
        }

        public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Array.Empty<AlertEvent>());

        public ValueTask<AlertEvent[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult(Array.Empty<AlertEvent>());
    }

    private class FakeFallbackWriter : IFallbackReadingStore
    {
        public List<ProcessedWeatherReading> Appended { get; } = new();
        public bool FailAppend { get; set; }

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            if (FailAppend)
            {
                throw new InvalidOperationException("Fallback append failed.");
            }

            Appended.Add(reading);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class AlwaysTriggeredRule : IWeatherRule
    {
        public string Name => "AlwaysTriggered";

        public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc) =>
            new(true, AlertSeverity.Warning, Name, "Always triggered.", reading.TemperatureC, 20.0);
    }

    private sealed class TemperatureThresholdRule(double thresholdC) : IWeatherRule
    {
        public string Name => "TemperatureThreshold";

        public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc) =>
            new(
                reading.Fields.Includes(ReadingFieldFlags.Temperature) && reading.TemperatureC > thresholdC,
                AlertSeverity.Warning,
                Name,
                "Temperature threshold exceeded.",
                reading.TemperatureC,
                thresholdC
            );
    }

    [Test]
    public async Task Pipeline_ShouldEnrichAndAppend_WhenReadingIsProcessed(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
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
        await pipeline.ProcessAsync(endpoint, raw, 1, false, cancellationToken);

        // Assert
        await Assert.That(readings.Appended).Count().IsEqualTo(1);
        var processed = readings.Appended[0];
        await Assert.That(processed.Endpoint.StationId).IsEqualTo("station1");
        await Assert.That(processed.TemperatureC).IsEqualTo(25.0);
        await Assert.That(processed.HumidityPercent).IsEqualTo(45.0);
        await Assert.That(processed.PressureHPa).IsEqualTo(1013.25);
        await Assert.That(Math.Abs(processed.DewPointC - 12.237651450925766)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(processed.AbsoluteHumidityGM3 - 10.334771992616442)).IsLessThan(0.000001);
        await Assert.That(Math.Abs(processed.GasScorePercent - 47.916666666666664)).IsLessThan(0.000001);
        await Assert
            .That(Math.Abs(processed.CalculateMeteorology().VirtualPotentialTemperatureK!.Value - 298.61645618289117))
            .IsLessThan(0.000001);
        await Assert.That(processed.Quality).IsEqualTo(ReadingQuality.Good);
        var published = await ReadPublishedReadingAsync(readingEvents, cancellationToken);
        await Assert.That(published).IsEqualTo(processed);
    }

    [Test]
    public async Task Pipeline_ShouldMarkShortTemperatureJumpSuspicious_WhenRecentBaselineIsStable(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance,
            new SensorAnomalyGate()
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        DateTimeOffset observedAt = new(2026, 6, 23, 7, 47, 55, TimeSpan.Zero);
        double[] baselineTemperatures = [28.62, 28.63, 28.62, 28.62, 28.63];
        for (int i = 0; i < baselineTemperatures.Length; i++)
        {
            await pipeline.ProcessAsync(
                endpoint,
                CreateRawReading(baselineTemperatures[i], observedAt.AddSeconds(i)),
                i + 1,
                false,
                cancellationToken
            );
        }

        // Act
        await pipeline.ProcessAsync(
            endpoint,
            CreateRawReading(28.80, observedAt.AddSeconds(5)),
            6,
            false,
            cancellationToken
        );

        // Assert
        await Assert.That(readings.Appended).Count().IsEqualTo(6);
        await Assert.That(readings.Appended[^1].TemperatureC).IsEqualTo(28.80);
        await Assert.That(readings.Appended[^1].Quality).IsEqualTo(ReadingQuality.Suspicious);
    }

    [Test]
    public async Task Pipeline_ShouldAcceptPersistentTemperatureShift_AfterAnomalyConfirmation(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance,
            new SensorAnomalyGate()
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        DateTimeOffset observedAt = new(2026, 6, 23, 7, 47, 55, TimeSpan.Zero);
        for (int i = 0; i < 5; i++)
        {
            await pipeline.ProcessAsync(
                endpoint,
                CreateRawReading(28.62, observedAt.AddSeconds(i)),
                i + 1,
                false,
                cancellationToken
            );
        }

        // Act
        await pipeline.ProcessAsync(
            endpoint,
            CreateRawReading(29.00, observedAt.AddSeconds(5)),
            6,
            false,
            cancellationToken
        );
        await pipeline.ProcessAsync(
            endpoint,
            CreateRawReading(29.01, observedAt.AddSeconds(6)),
            7,
            false,
            cancellationToken
        );
        await pipeline.ProcessAsync(
            endpoint,
            CreateRawReading(29.02, observedAt.AddSeconds(7)),
            8,
            false,
            cancellationToken
        );
        await pipeline.ProcessAsync(
            endpoint,
            CreateRawReading(29.03, observedAt.AddSeconds(8)),
            9,
            false,
            cancellationToken
        );

        // Assert
        await Assert.That(readings.Appended[^4].Quality).IsEqualTo(ReadingQuality.Suspicious);
        await Assert.That(readings.Appended[^3].Quality).IsEqualTo(ReadingQuality.Suspicious);
        await Assert.That(readings.Appended[^2].Quality).IsEqualTo(ReadingQuality.Good);
        await Assert.That(readings.Appended[^1].Quality).IsEqualTo(ReadingQuality.Good);
    }

    [Test]
    public async Task ReadingEvents_ShouldBroadcastToEachSubscriber(CancellationToken cancellationToken)
    {
        // Arrange
        using var readingEvents = new WeatherReadingEventBus();
        using var firstSubscription = readingEvents.Subscribe();
        using var secondSubscription = readingEvents.Subscribe();
        var reading = CreateProcessedReading("station1");

        // Act
        readingEvents.Publish(in reading);

        // Assert
        var firstPublished = await ReadSubscribedReadingAsync(firstSubscription, cancellationToken);
        var secondPublished = await ReadSubscribedReadingAsync(secondSubscription, cancellationToken);
        await Assert.That(firstPublished).IsEqualTo(reading);
        await Assert.That(secondPublished).IsEqualTo(reading);
    }

    [Test]
    public async Task Pipeline_ShouldPublish_WhenDurableAppendFails(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore { FailAppend = true };
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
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
        await pipeline.ProcessAsync(endpoint, raw, 1, false, cancellationToken);

        // Assert
        await Assert.That(readings.Appended).IsEmpty();
        await Assert.That(fallback.Appended).Count().IsEqualTo(1);
        var published = await ReadPublishedReadingAsync(readingEvents, cancellationToken);
        await Assert.That(published.Endpoint.StationId).IsEqualTo("station1");
    }

    [Test]
    public async Task Pipeline_ShouldRecordAlerts_WhenDurableAppendFails(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore { FailAppend = true };
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            [new AlwaysTriggeredRule()],
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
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
        await pipeline.ProcessAsync(endpoint, raw, 1, false, cancellationToken);

        // Assert
        await Assert.That(fallback.Appended).Count().IsEqualTo(1);
        await Assert.That(alerts.Appended).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Pipeline_ShouldNotPublishOrRecordAlerts_WhenDurableAndFallbackWritesFail(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var readings = new FakeReadingStore { FailAppend = true };
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter { FailAppend = true };

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();
        using var subscription = readingEvents.Subscribe();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            [new AlwaysTriggeredRule()],
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );

        // Act
        await pipeline.ProcessAsync(endpoint, CreateRawReading(25.0), 1, false, cancellationToken);

        // Assert
        await Assert.That(readings.Appended).IsEmpty();
        await Assert.That(fallback.Appended).IsEmpty();
        await Assert.That(alerts.Appended).IsEmpty();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(50));
        bool published;
        try
        {
            published = await subscription.Reader.WaitToReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            published = false;
        }

        await Assert.That(published).IsFalse();
    }

    [Test]
    public async Task Pipeline_ShouldContinue_WhenPressureTrendLookupFails(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore { FailClosestPressureRead = true };
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            Array.Empty<IWeatherRule>(),
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );

        // Act
        await pipeline.ProcessAsync(endpoint, CreateRawReading(25.0), 1, false, cancellationToken);

        // Assert
        await Assert.That(readings.Appended).Count().IsEqualTo(1);
        await Assert.That(readings.Appended[0].PressureTrendHPa1h).IsNull();
        var published = await ReadPublishedReadingAsync(readingEvents, cancellationToken);
        await Assert.That(published.PressureTrendHPa1h).IsNull();
    }

    [Test]
    public async Task Pipeline_ShouldRetryAlert_WhenFirstAlertAppendFails(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore { FailAppendsRemaining = 1 };
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            [new AlwaysTriggeredRule()],
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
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
        await pipeline.ProcessAsync(endpoint, raw, 1, false, cancellationToken);
        await pipeline.ProcessAsync(endpoint, raw, 2, false, cancellationToken);

        // Assert
        await Assert.That(alerts.Appended).Count().IsEqualTo(1);
        await Assert.That(alerts.Appended[0].RuleName).IsEqualTo("AlwaysTriggered");
    }

    [Test]
    public async Task Pipeline_ShouldSuppressDuplicateAlerts_UntilRuleClears(CancellationToken cancellationToken)
    {
        // Arrange
        var readings = new FakeReadingStore();
        var alerts = new FakeAlertStore();
        var fallback = new FakeFallbackWriter();

        var validator = new TelemetryValidator();
        var enricher = new TelemetryEnricher(validator);
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readings,
            alerts,
            [new TemperatureThresholdRule(20.0)],
            enricher,
            fallback,
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );

        // Act
        await pipeline.ProcessAsync(endpoint, CreateRawReading(25.0), 1, false, cancellationToken);
        await pipeline.ProcessAsync(endpoint, CreateRawReading(26.0), 2, false, cancellationToken);
        await pipeline.ProcessAsync(endpoint, CreateRawReading(10.0), 3, false, cancellationToken);
        await pipeline.ProcessAsync(endpoint, CreateRawReading(27.0), 4, false, cancellationToken);

        // Assert
        await Assert.That(alerts.Appended).Count().IsEqualTo(2);
        await Assert.That(alerts.Appended[0].Value).IsEqualTo(25.0);
        await Assert.That(alerts.Appended[1].Value).IsEqualTo(27.0);
    }

    private static async ValueTask<ProcessedWeatherReading> ReadPublishedReadingAsync(
        WeatherReadingEventBus readingEvents,
        CancellationToken cancellationToken
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        return await readingEvents.Readings.ReadAsync(timeout.Token);
    }

    private static async ValueTask<ProcessedWeatherReading> ReadSubscribedReadingAsync(
        WeatherReadingEventBus.WeatherReadingSubscription subscription,
        CancellationToken cancellationToken
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        return await subscription.Reader.ReadAsync(timeout.Token);
    }

    private static ProcessedWeatherReading CreateProcessedReading(string stationId) =>
        new(
            new SensorEndpoint(
                stationId,
                "loc",
                null,
                "123",
                "name",
                Bme680Hardware.PrimaryI2cAddress,
                SensorKind.Bme680
            ),
            DateTimeOffset.UtcNow,
            1,
            25.0,
            45.0,
            1013.25,
            50000,
            12.2,
            10.3,
            47.9,
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            12.5
        );

    private static RawBme680Reading CreateRawReading(
        double temperatureC,
        DateTimeOffset? observedAtUtc = null,
        double humidityPercent = 45.0,
        double pressureHPa = 1013.25
    ) =>
        new(
            observedAtUtc ?? DateTimeOffset.UtcNow,
            temperatureC,
            humidityPercent,
            pressureHPa,
            50000,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            12.5
        );
}
