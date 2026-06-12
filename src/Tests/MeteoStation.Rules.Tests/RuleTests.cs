using System;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Rules;
using Microsoft.Extensions.Options;

namespace MeteoStation.Rules.Tests;

public class RuleTests
{
    private static IOptions<RuleOptions> CreateOptions(RuleOptions rules)
    {
        return Options.Create(rules);
    }

    [Test]
    public async Task FrostRule_ShouldTrigger_WhenTemperatureIsBelowThreshold()
    {
        // Arrange
        var options = CreateOptions(new RuleOptions { FrostWarningC = 2.0 });
        var rule = new FrostRule(options);
        var endpoint = new SensorEndpoint("station1", "loc", "123", "name", 0x76, SensorKind.Bme680);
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
    public async Task FrostRule_ShouldNotTrigger_WhenTemperatureIsAboveThreshold()
    {
        // Arrange
        var options = CreateOptions(new RuleOptions { FrostWarningC = 2.0 });
        var rule = new FrostRule(options);
        var endpoint = new SensorEndpoint("station1", "loc", "123", "name", 0x76, SensorKind.Bme680);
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
    public async Task HighHumidityRule_ShouldTrigger_WhenHumidityIsAboveThreshold()
    {
        // Arrange
        var options = CreateOptions(new RuleOptions { HighHumidityPercent = 80.0 });
        var rule = new HighHumidityRule(options);
        var endpoint = new SensorEndpoint("station1", "loc", "123", "name", 0x76, SensorKind.Bme680);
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
    public async Task SensorWarmupRule_ShouldTrigger_WhenSensorIsWarmingUp()
    {
        // Arrange
        var rule = new SensorWarmupRule();
        var endpoint = new SensorEndpoint("station1", "loc", "123", "name", 0x76, SensorKind.Bme680);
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
}
