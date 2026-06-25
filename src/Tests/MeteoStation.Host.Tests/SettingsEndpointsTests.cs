using MeteoStation.Configuration;
using MeteoStation.Host.Endpoints;

namespace MeteoStation.Host.Tests;

public sealed class SettingsEndpointsTests
{
    [Test]
    public async Task GetChangedAdapterSerials_ShouldRequestReconnect_WhenResetDropsRuntimeOnlyDiscoveredAdapter(
        CancellationToken cancellationToken
    )
    {
        var previous = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true, WarmupSeconds = 180 },
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "FT232H FTA1",
                    Serial = "FTA1",
                    I2cFrequencyKHz = 400,
                    PeriodMs = 1_500,
                },
            ],
        };
        var next = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true, WarmupSeconds = 180 },
            Adapters = [],
        };

        string[] serials = [.. SettingsEndpoints.GetChangedAdapterSerials(previous, next)];

        await Assert.That(serials).Count().IsEqualTo(1);
        await Assert.That(serials[0]).IsEqualTo("FTA1");
    }

    [Test]
    public async Task GetChangedAdapterSerials_ShouldNotRequestReconnect_WhenAdapterRuntimeValuesAreUnchanged(
        CancellationToken cancellationToken
    )
    {
        var previous = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true, WarmupSeconds = 180 },
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "FT232H FTA1",
                    Serial = "FTA1",
                    I2cFrequencyKHz = 400,
                    PeriodMs = 1_500,
                },
            ],
        };
        var next = new MeteoStationOptions
        {
            Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true, WarmupSeconds = 180 },
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "FT232H FTA1",
                    Serial = "FTA1",
                    I2cFrequencyKHz = 400,
                    PeriodMs = 1_500,
                },
            ],
        };

        string[] serials = [.. SettingsEndpoints.GetChangedAdapterSerials(previous, next)];

        await Assert.That(serials).IsEmpty();
    }
}
