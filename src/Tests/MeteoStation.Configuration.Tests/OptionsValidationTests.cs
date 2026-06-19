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
                            ElevationM = 150.0,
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
                            ElevationM = 150.0,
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
    public async Task OptionsValidator_ShouldFail_WhenSensorAddressIsMalformed()
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "1234",
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "not-an-address",
                            Location = "loc",
                            ElevationM = 150.0,
                        },
                    ],
                },
            ],
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("Sensor 's1' uses invalid BME680 address 'not-an-address'.");
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenAcquisitionPeriodIsOutOfRange()
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { DefaultPeriodMs = 0 },
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "1234",
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "0x76",
                            Location = "loc",
                            ElevationM = 150.0,
                        },
                    ],
                },
            ],
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert
            .That(result.FailureMessage)
            .Contains("Default acquisition period must be between 250 and 600000 ms.");
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenUiCadenceIsOutOfRange()
    {
        var options = new MeteoStationOptions
        {
            Ui = new UiOptions { StatusSnapshotSeconds = 0, ChartSnapshotSeconds = 0 },
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "TestAdapter",
                    Serial = "1234",
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = "0x76",
                            Location = "loc",
                            ElevationM = 150.0,
                        },
                    ],
                },
            ],
        };
        var validator = new MeteoStationOptionsValidator();

        var result = validator.Validate(null, options);

        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("Live status cadence must be between 1 and 3600 seconds.");
        await Assert.That(result.FailureMessage).Contains("Live chart cadence must be between 1 and 3600 seconds.");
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
                            ElevationM = 100.0,
                        },
                        new SensorOptions
                        {
                            StationId = "s2",
                            Address = "0x77",
                            Location = "loc",
                            ElevationM = 200.0,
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

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenSensorElevationIsOutOfRange()
    {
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
                            ElevationM = 10_000.0,
                        },
                    },
                },
            },
        };
        var validator = new MeteoStationOptionsValidator();

        var result = validator.Validate(null, options);

        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("Sensor 's1' uses unsupported elevation 10000 m.");
    }
}
