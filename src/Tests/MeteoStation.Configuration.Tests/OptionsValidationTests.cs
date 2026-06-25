using System;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Configuration.Tests;

public class OptionsValidationTests
{
    [Test]
    public async Task TryParseI2cAddress_ShouldTrimDecimalAndHexValues(CancellationToken cancellationToken)
    {
        bool parsedHex = OptionsValidation.TryParseI2cAddress(
            $"  {Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress)}  ",
            out byte hexAddress
        );
        bool parsedDecimal = OptionsValidation.TryParseI2cAddress(" 119 ", out byte decimalAddress);

        await Assert.That(parsedHex).IsTrue();
        await Assert.That(hexAddress).IsEqualTo(Bme680Hardware.PrimaryI2cAddress);
        await Assert.That(parsedDecimal).IsTrue();
        await Assert.That(decimalAddress).IsEqualTo(Bme680Hardware.SecondaryI2cAddress);
    }

    [Test]
    public async Task RuntimeSettingsApplyTo_ShouldUseLastMatchingAdapterRuntimeSettings(
        CancellationToken cancellationToken
    )
    {
        var runtimeSettings = new MeteoStationRuntimeSettings
        {
            Acquisition = new AcquisitionOptions { DefaultPeriodMs = 2_000, DefaultI2cFrequencyKHz = 100 },
            Rules = new RuleOptions(),
            Ui = new UiOptions(),
            Adapters =
            [
                new RuntimeAdapterSettings
                {
                    Name = "old-name",
                    Serial = "abc",
                    I2cFrequencyKHz = 100,
                    PeriodMs = 1_000,
                },
                new RuntimeAdapterSettings
                {
                    Name = "new-name",
                    Serial = "ABC",
                    I2cFrequencyKHz = 400,
                    PeriodMs = 2_000,
                },
            ],
        };
        var startupOptions = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "startup",
                    Serial = "abc",
                    I2cFrequencyKHz = 100,
                    PeriodMs = 500,
                },
            ],
        };

        MeteoStationOptions applied = runtimeSettings.ApplyTo(startupOptions);

        await Assert.That(applied.Adapters).Count().IsEqualTo(1);
        await Assert.That(applied.Adapters[0].Name).IsEqualTo("new-name");
        await Assert.That(applied.Adapters[0].I2cFrequencyKHz).IsEqualTo<uint?>(400);
        await Assert.That(applied.Adapters[0].PeriodMs).IsEqualTo<int?>(2_000);
    }

    [Test]
    public async Task RuntimeSettingsApplyTo_ShouldIncludeRuntimeAdapters_WhenStartupAdaptersAreEmptyAndAutoDiscoveryIsEnabled(
        CancellationToken cancellationToken
    )
    {
        var runtimeSettings = new MeteoStationRuntimeSettings
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true },
            Rules = new RuleOptions(),
            Ui = new UiOptions(),
            Adapters =
            [
                new RuntimeAdapterSettings
                {
                    Name = "FT232H FTA1",
                    Serial = "FTA1",
                    I2cFrequencyKHz = 400,
                    PeriodMs = 1_500,
                },
            ],
        };
        var startupOptions = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true },
            Adapters = [],
        };

        MeteoStationOptions applied = runtimeSettings.ApplyTo(startupOptions);

        await Assert.That(applied.Adapters).Count().IsEqualTo(1);
        await Assert.That(applied.Adapters[0].Name).IsEqualTo("FT232H FTA1");
        await Assert.That(applied.Adapters[0].Serial).IsEqualTo("FTA1");
        await Assert.That(applied.Adapters[0].I2cFrequencyKHz).IsEqualTo<uint?>(400);
        await Assert.That(applied.Adapters[0].PeriodMs).IsEqualTo<int?>(1_500);
        await Assert.That(applied.Adapters[0].Sensors).IsEmpty();
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenNoAdaptersConfigured(CancellationToken cancellationToken)
    {
        // Arrange
        var options = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = false },
            Adapters = Array.Empty<AdapterOptions>(),
        };
        var validator = new MeteoStationOptionsValidator();

        // Act
        var result = validator.Validate(null, options);

        // Assert
        await Assert.That(result.Failed).IsTrue();
        await Assert
            .That(result.FailureMessage)
            .Contains("At least one adapter must be configured when hardware auto-discovery is disabled.");
    }

    [Test]
    public async Task OptionsValidator_ShouldSucceed_WhenNoAdaptersConfiguredAndAutoDiscoveryIsEnabled(
        CancellationToken cancellationToken
    )
    {
        var options = new MeteoStationOptions { Adapters = Array.Empty<AdapterOptions>() };
        var validator = new MeteoStationOptionsValidator();

        var result = validator.Validate(null, options);

        await Assert.That(result.Succeeded).IsTrue();
    }

    [Test]
    public async Task OptionsValidator_ShouldSucceed_WhenAdapterNameIsBlankAndAutoDiscoveryIsEnabled(
        CancellationToken cancellationToken
    )
    {
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = string.Empty,
                    Serial = "1234",
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "s1",
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                            Location = "BME680 Primary",
                            ElevationM = 150.0,
                        },
                    ],
                },
            ],
        };
        var validator = new MeteoStationOptionsValidator();

        var result = validator.Validate(null, options);

        await Assert.That(result.Succeeded).IsTrue();
    }

    [Test]
    public async Task OptionsValidator_ShouldSucceed_WhenSensorIdentityIsBlankAndAutoDiscoveryIsEnabled(
        CancellationToken cancellationToken
    )
    {
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = string.Empty,
                    Serial = "1234",
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = string.Empty,
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                            ElevationM = 150.0,
                        },
                    ],
                },
            ],
        };
        var validator = new MeteoStationOptionsValidator();

        var result = validator.Validate(null, options);

        await Assert.That(result.Succeeded).IsTrue();
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenAdapterHasNoSerial(CancellationToken cancellationToken)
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
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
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
    public async Task OptionsValidator_ShouldFail_WhenSensorHasUnsupportedAddress(CancellationToken cancellationToken)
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
    public async Task OptionsValidator_ShouldFail_WhenSensorAddressIsMalformed(CancellationToken cancellationToken)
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
    public async Task OptionsValidator_ShouldFail_WhenAcquisitionPeriodIsOutOfRange(CancellationToken cancellationToken)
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
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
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
            .Contains(
                $"Default acquisition period must be between {MeteoStationOptionLimits.AcquisitionPeriodMs.Min} and {MeteoStationOptionLimits.AcquisitionPeriodMs.Max} ms."
            );
    }

    [Test]
    public async Task OptionsValidator_ShouldFail_WhenUiCadenceIsOutOfRange(CancellationToken cancellationToken)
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
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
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
    public async Task OptionsValidator_ShouldSucceed_WhenConfigurationIsValid(CancellationToken cancellationToken)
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
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                            Location = "loc",
                            ElevationM = 100.0,
                        },
                        new SensorOptions
                        {
                            StationId = "s2",
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.SecondaryI2cAddress),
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
    public async Task OptionsValidator_ShouldFail_WhenSensorElevationIsOutOfRange(CancellationToken cancellationToken)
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
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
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
