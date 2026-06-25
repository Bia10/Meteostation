using System.Globalization;
using System.Text.Json;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Storage.Jsonl;
using Microsoft.Extensions.Options;

namespace MeteoStation.Pipeline.Tests;

public class JsonlFallbackWriterTests
{
    [Test]
    public async Task AppendAsync_ShouldWriteEscapedJsonLineWithFullPayload(CancellationToken cancellationToken)
    {
        string root = CreateTempRoot();
        string path = Path.Combine(root, "fallback-readings.jsonl");
        try
        {
            using var writer = CreateWriter(path);
            var reading = CreateReading(
                stationId: "station-\"quoted\"-\\-line\nnext",
                location: "lab\nnorth",
                elevationM: 215.5,
                sampleIndex: 42,
                pressureTrendHPa1h: -1.25,
                quality: ReadingQuality.Partial,
                isWarmup: true
            );

            await writer.AppendAsync(reading, cancellationToken);

            string json = await File.ReadAllTextAsync(path, cancellationToken);
            string[] lines = json.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines).Count().IsEqualTo(1);

            using var document = JsonDocument.Parse(lines[0]);
            await AssertReadingMatchesAsync(document.RootElement, reading);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Test]
    public async Task AppendAsync_ShouldCreateDirectoryAndAppendMultipleReadings(CancellationToken cancellationToken)
    {
        string root = CreateTempRoot();
        string path = Path.Combine(root, "nested", "fallback-readings.jsonl");
        try
        {
            using var writer = CreateWriter(path);
            var firstReading = CreateReading(
                stationId: new('s', 512),
                elevationM: null,
                pressureTrendHPa1h: null,
                sampleIndex: 7
            );
            var secondReading = CreateReading(
                stationId: "station-2",
                location: "greenhouse",
                elevationM: 45.25,
                sampleIndex: 8,
                temperatureC: 18.5,
                humidityPercent: 55.75,
                pressureHPa: 1007.8,
                gasResistanceOhms: 41_500,
                dewPointC: 9.4,
                absoluteHumidityGM3: 8.7,
                gasScorePercent: 61.2,
                pressureTrendHPa1h: 0.75,
                quality: ReadingQuality.Warmup,
                isWarmup: true,
                readDurationMs: 9.1,
                i2cAddress: Bme680Hardware.SecondaryI2cAddress
            );

            await writer.AppendAsync(firstReading, cancellationToken);
            await writer.AppendAsync(secondReading, cancellationToken);

            string json = await File.ReadAllTextAsync(path, cancellationToken);
            string[] lines = json.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines).Count().IsEqualTo(2);

            using var firstDocument = JsonDocument.Parse(lines[0]);
            await AssertReadingMatchesAsync(firstDocument.RootElement, firstReading);

            using var secondDocument = JsonDocument.Parse(lines[1]);
            await AssertReadingMatchesAsync(secondDocument.RootElement, secondReading);
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    [Test]
    public async Task AppendAsync_ShouldResolveRelativePathsAgainstDataRoot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string dataRootPath = CreateTempRoot();
        string relativePath = Path.Combine("nested", "fallback-readings.jsonl");
        string expectedPath = Path.Combine(dataRootPath, relativePath);

        try
        {
            using var writer = CreateWriter(relativePath, dataRootPath);

            await writer.AppendAsync(CreateReading("station-1"), cancellationToken);

            await Assert.That(File.Exists(expectedPath)).IsTrue();
        }
        finally
        {
            DeleteTempRoot(dataRootPath);
        }
    }

    [Test]
    public async Task AppendAsync_ShouldThrowObjectDisposedExceptionAfterDispose(CancellationToken cancellationToken)
    {
        string root = CreateTempRoot();
        string path = Path.Combine(root, "fallback-readings.jsonl");
        try
        {
            var writer = CreateWriter(path);
            writer.Dispose();

            await Assert
                .That(async () => await writer.AppendAsync(CreateReading("station-1"), cancellationToken))
                .Throws<ObjectDisposedException>();
        }
        finally
        {
            DeleteTempRoot(root);
        }
    }

    private static JsonlFallbackWriter CreateWriter(string path, string? dataRootPath = null) =>
        new(
            Options.Create(new StorageOptions { JsonlFallbackPath = path }),
            string.IsNullOrWhiteSpace(dataRootPath) ? null : new MeteoStationPathContext(dataRootPath, dataRootPath)
        );

    private static string CreateTempRoot() =>
        Path.Combine(Path.GetTempPath(), "MeteoStationTests", Guid.NewGuid().ToString("N"));

    private static void DeleteTempRoot(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task AssertReadingMatchesAsync(JsonElement rootElement, ProcessedWeatherReading reading)
    {
        await Assert.That(rootElement.GetProperty("stationId").GetString()).IsEqualTo(reading.Endpoint.StationId);
        await Assert.That(rootElement.GetProperty("location").GetString()).IsEqualTo(reading.Endpoint.Location);
        if (reading.Endpoint.ElevationM is double elevationM)
        {
            await Assert.That(rootElement.GetProperty("elevationM").GetDouble()).IsEqualTo(elevationM);
        }
        else
        {
            await Assert.That(rootElement.GetProperty("elevationM").ValueKind).IsEqualTo(JsonValueKind.Null);
        }

        await Assert
            .That(rootElement.GetProperty("adapterSerial").GetString())
            .IsEqualTo(reading.Endpoint.AdapterSerial);
        await Assert.That(rootElement.GetProperty("adapterName").GetString()).IsEqualTo(reading.Endpoint.AdapterName);
        await Assert.That(rootElement.GetProperty("i2cAddress").GetInt32()).IsEqualTo((int)reading.Endpoint.I2cAddress);
        await Assert
            .That(rootElement.GetProperty("sensorKind").GetString())
            .IsEqualTo(reading.Endpoint.Kind.ToString());
        await Assert
            .That(rootElement.GetProperty("observedAtUtc").GetDateTimeOffset())
            .IsEqualTo(reading.ObservedAtUtc);
        await Assert.That(rootElement.GetProperty("sampleIndex").GetInt64()).IsEqualTo(reading.SampleIndex);
        await Assert.That(rootElement.GetProperty("temperatureC").GetDouble()).IsEqualTo(reading.TemperatureC);
        await Assert.That(rootElement.GetProperty("humidityPercent").GetDouble()).IsEqualTo(reading.HumidityPercent);
        await Assert.That(rootElement.GetProperty("pressureHPa").GetDouble()).IsEqualTo(reading.PressureHPa);
        await Assert
            .That(rootElement.GetProperty("gasResistanceOhms").GetDouble())
            .IsEqualTo(reading.GasResistanceOhms);
        await Assert.That(rootElement.GetProperty("dewPointC").GetDouble()).IsEqualTo(reading.DewPointC);
        await Assert
            .That(rootElement.GetProperty("absoluteHumidityGM3").GetDouble())
            .IsEqualTo(reading.AbsoluteHumidityGM3);
        await Assert.That(rootElement.GetProperty("gasScorePercent").GetDouble()).IsEqualTo(reading.GasScorePercent);
        if (reading.PressureTrendHPa1h is double pressureTrendHPa1h)
        {
            await Assert.That(rootElement.GetProperty("pressureTrendHPa1h").GetDouble()).IsEqualTo(pressureTrendHPa1h);
        }
        else
        {
            await Assert.That(rootElement.GetProperty("pressureTrendHPa1h").ValueKind).IsEqualTo(JsonValueKind.Null);
        }

        await Assert.That(rootElement.GetProperty("fields").GetInt32()).IsEqualTo((int)reading.Fields);
        await Assert.That(rootElement.GetProperty("quality").GetString()).IsEqualTo(reading.Quality.ToString());
        await Assert.That(rootElement.GetProperty("isWarmup").GetBoolean()).IsEqualTo(reading.IsWarmup);
        await Assert.That(rootElement.GetProperty("readDurationMs").GetDouble()).IsEqualTo(reading.ReadDurationMs);
    }

    private static ProcessedWeatherReading CreateReading(
        string stationId,
        string location = "lab",
        double? elevationM = 215.0,
        long sampleIndex = 1,
        double temperatureC = 25.25,
        double humidityPercent = 45.5,
        double pressureHPa = 1013.25,
        double gasResistanceOhms = 50_000,
        double dewPointC = 12.2,
        double absoluteHumidityGM3 = 10.3,
        double gasScorePercent = 47.9,
        double? pressureTrendHPa1h = null,
        ReadingFieldFlags fields =
            ReadingFieldFlags.Temperature | ReadingFieldFlags.Humidity | ReadingFieldFlags.Pressure,
        ReadingQuality quality = ReadingQuality.Good,
        bool isWarmup = false,
        double readDurationMs = 12.5,
        string adapterSerial = "serial123",
        string adapterName = "ft232h",
        byte i2cAddress = Bme680Hardware.PrimaryI2cAddress,
        SensorKind kind = SensorKind.Bme680
    ) =>
        new(
            new SensorEndpoint(stationId, location, elevationM, adapterSerial, adapterName, i2cAddress, kind),
            DateTimeOffset.Parse("2026-06-21T12:34:56Z", CultureInfo.InvariantCulture),
            sampleIndex,
            temperatureC,
            humidityPercent,
            pressureHPa,
            gasResistanceOhms,
            dewPointC,
            absoluteHumidityGM3,
            gasScorePercent,
            pressureTrendHPa1h,
            fields,
            quality,
            isWarmup,
            readDurationMs
        );
}
