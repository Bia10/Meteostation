using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class StationDisplayLookupTests
{
    [Test]
    public async Task Resolve_ShouldPreferLatestReadingMetadata(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] latest =
        [
            CreateReading("auto-bme680-ftpma1on-76", "BME680 Primary", "ftpma1on", "FT232H FTPMA1ON"),
        ];

        var displayNames = StationDisplayLookup.Create(latest);
        StationDisplayNames display = StationDisplayLookup.Resolve(displayNames, "auto-bme680-ftpma1on-76");

        await Assert.That(display.SensorName).IsEqualTo("BME680 Primary");
        await Assert.That(display.AdapterName).IsEqualTo("FT232H FTPMA1ON");
        await Assert.That(display.StationName).IsEqualTo("FT232H FTPMA1ON / BME680 Primary");
    }

    [Test]
    public async Task Resolve_ShouldFallbackToFriendlyAutoDiscoveryName(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        StationDisplayNames display = StationDisplayLookup.Resolve("auto-bme680-ftpma1on-77", "ftpma1on");

        await Assert.That(display.SensorName).IsEqualTo("BME680 Secondary");
        await Assert.That(display.AdapterName).IsEqualTo("FT232H FTPMA1ON");
        await Assert.That(display.StationName).IsEqualTo("FT232H FTPMA1ON / BME680 Secondary");
    }

    private static ProcessedWeatherReading CreateReading(
        string stationId,
        string location,
        string adapterSerial,
        string adapterName
    ) =>
        new(
            new SensorEndpoint(
                stationId,
                location,
                null,
                adapterSerial,
                adapterName,
                Bme680Hardware.PrimaryI2cAddress,
                SensorKind.Bme680
            ),
            DateTimeOffset.UtcNow,
            1,
            29.6,
            56.0,
            999.7,
            50_000.0,
            11.0,
            9.5,
            82.0,
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            2.0
        );
}
