using System;
using System.Threading.Tasks;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Configuration.Tests;

public class OptionsValidationTests
{
    [Test]
    public async Task OptionsValidator_ShouldFail_WhenNoAdaptersConfigured()
    {
        // Arrange
        var options = new MeteoStationOptions { Adapters = Array.Empty<AdapterOptions>() };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("At least one adapter must be configured.");
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenAdapterHasNoSerial()
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Adapters = new[]
            {
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "",
                    Sensors = new[]
                    {
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "0x76",
                            Location = "loc",
                        },
                    },
                },
            },
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("Adapter 'TestAdapter' has no serial.");
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenSensorHasUnsupportedAddress()
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Adapters = new[]
            {
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "1234",
                    Sensors = new[]
                    {
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "0x55",
                            Location = "loc",
                        },
                    },
                },
            },
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("Sensor 's1' uses unsupported BME680 address 0x55.");
    }

    [Test]
    public async Task OptionsValidator_ShouldSucceed_WhenConfigurationIsValid()
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Adapters = new[]
            {
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "1234",
                    Sensors = new[]
                    {
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "0x76",
                            Location = "loc",
                        },
                        new SensorOptions
                        {
                            StationId = "s2",
                            Address = "0x77",
                            Location = "loc",
                        },
                    },
                },
            },
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Succeeded).IsTrue();
    }
}
