using System;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Rules;

namespace MeteoStation.Rules.Tests;

public class RuleTests
{
    private static TestSettings CreateSettings(RuleOptions rules) =>
        new(new MeteoStationRuntimeSettings { Rules = rules });

    [Test]
    public async Task FrostRule_ShouldTrigger_WhenTemperatureIsBelowThreshold(CancellationToken cancellationToken)
    {
        // Arrange
        var settings = CreateSettings(new RuleOptions { FrostWarningC = 2.0 });
        var rule = new FrostRule(settings);
        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            1.5,
            50,
            1000,
            100,
            0,
            0,
            0,
            null,
            ReadingFieldFlags.Temperature,
            ReadingQuality.Good,
            false,
            5
        );

        // Act
        var result = rule.Evaluate(reading, DateTimeOffset.UtcNow);

        // Assert
        await Assert.That(result.Triggered).IsTrue();
        await Assert.That(result.Severity).IsEqualTo(AlertSeverity.Warning);
        await Assert.That(result.Value).IsEqualTo(1.5);
    }

    [Test]
    public async Task FrostRule_ShouldNotTrigger_WhenTemperatureIsAboveThreshold(CancellationToken cancellationToken)
    {
        // Arrange
        var settings = CreateSettings(new RuleOptions { FrostWarningC = 2.0 });
        var rule = new FrostRule(settings);
        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            2.5,
            50,
            1000,
            100,
            0,
            0,
            0,
            null,
            ReadingFieldFlags.Temperature,
            ReadingQuality.Good,
            false,
            5
        );

        // Act
        var result = rule.Evaluate(reading, DateTimeOffset.UtcNow);

        // Assert
        await Assert.That(result.Triggered).IsFalse();
    }

    [Test]
    public async Task HighHumidityRule_ShouldTrigger_WhenHumidityIsAboveThreshold(CancellationToken cancellationToken)
    {
        // Arrange
        var settings = CreateSettings(new RuleOptions { HighHumidityPercent = 80.0 });
        var rule = new HighHumidityRule(settings);
        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            20.0,
            85.0,
            1000,
            100,
            0,
            0,
            0,
            null,
            ReadingFieldFlags.Humidity,
            ReadingQuality.Good,
            false,
            5
        );

        // Act
        var result = rule.Evaluate(reading, DateTimeOffset.UtcNow);

        // Assert
        await Assert.That(result.Triggered).IsTrue();
        await Assert.That(result.Value).IsEqualTo(85.0);
    }

    [Test]
    public async Task FrostRule_ShouldUseLatestRuntimeSettings(CancellationToken cancellationToken)
    {
        var settings = CreateSettings(new RuleOptions { FrostWarningC = 1.0 });
        var rule = new FrostRule(settings);
        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            1.5,
            50,
            1000,
            100,
            0,
            0,
            0,
            null,
            ReadingFieldFlags.Temperature,
            ReadingQuality.Good,
            false,
            5
        );

        var before = rule.Evaluate(reading, DateTimeOffset.UtcNow);
        settings.Replace(new MeteoStationRuntimeSettings { Rules = new RuleOptions { FrostWarningC = 2.0 } });
        var after = rule.Evaluate(reading, DateTimeOffset.UtcNow);

        await Assert.That(before.Triggered).IsFalse();
        await Assert.That(after.Triggered).IsTrue();
        await Assert.That(after.Threshold).IsEqualTo(2.0);
    }

    [Test]
    public async Task SensorWarmupRule_ShouldTrigger_WhenSensorIsWarmingUp(CancellationToken cancellationToken)
    {
        // Arrange
        var rule = new SensorWarmupRule();
        var endpoint = new SensorEndpoint(
            "station1",
            "loc",
            null,
            "123",
            "name",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            20.0,
            50.0,
            1000,
            100,
            0,
            0,
            0,
            null,
            ReadingFieldFlags.Temperature,
            ReadingQuality.Warmup,
            true,
            5
        );

        // Act
        var result = rule.Evaluate(reading, DateTimeOffset.UtcNow);

        // Assert
        await Assert.That(result.Triggered).IsTrue();
        await Assert.That(result.Severity).IsEqualTo(AlertSeverity.Info);
    }

    private sealed class TestSettings(MeteoStationRuntimeSettings current) : IMeteoStationSettings
    {
        public MeteoStationRuntimeSettings Current { get; private set; } = current;
        public DateTimeOffset UpdatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<MeteoStationRuntimeSettings> LoadAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Current);

        public ValueTask ApplyAsync(MeteoStationRuntimeSettings settings, CancellationToken cancellationToken)
        {
            Replace(settings);
            return ValueTask.CompletedTask;
        }

        public void Replace(MeteoStationRuntimeSettings settings)
        {
            Current = settings;
            UpdatedAtUtc = DateTimeOffset.UtcNow;
        }
    }
}
