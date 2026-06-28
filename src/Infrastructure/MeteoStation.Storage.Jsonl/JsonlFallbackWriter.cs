using System.Buffers;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Jsonl;

public sealed class JsonlFallbackWriter(IOptions<StorageOptions> options, MeteoStationPathContext? pathContext = null)
    : IFallbackReadingStore,
        IDisposable,
        IAsyncDisposable
{
    private static readonly JsonEncodedText StationIdProperty = JsonEncodedText.Encode("stationId");
    private static readonly JsonEncodedText LocationProperty = JsonEncodedText.Encode("location");
    private static readonly JsonEncodedText ElevationMProperty = JsonEncodedText.Encode("elevationM");
    private static readonly JsonEncodedText AdapterSerialProperty = JsonEncodedText.Encode("adapterSerial");
    private static readonly JsonEncodedText AdapterNameProperty = JsonEncodedText.Encode("adapterName");
    private static readonly JsonEncodedText I2cAddressProperty = JsonEncodedText.Encode("i2cAddress");
    private static readonly JsonEncodedText SensorKindProperty = JsonEncodedText.Encode("sensorKind");
    private static readonly JsonEncodedText ObservedAtUtcProperty = JsonEncodedText.Encode("observedAtUtc");
    private static readonly JsonEncodedText SampleIndexProperty = JsonEncodedText.Encode("sampleIndex");
    private static readonly JsonEncodedText TemperatureCProperty = JsonEncodedText.Encode("temperatureC");
    private static readonly JsonEncodedText HumidityPercentProperty = JsonEncodedText.Encode("humidityPercent");
    private static readonly JsonEncodedText PressureHPaProperty = JsonEncodedText.Encode("pressureHPa");
    private static readonly JsonEncodedText GasResistanceOhmsProperty = JsonEncodedText.Encode("gasResistanceOhms");
    private static readonly JsonEncodedText DewPointCProperty = JsonEncodedText.Encode("dewPointC");
    private static readonly JsonEncodedText AbsoluteHumidityGM3Property = JsonEncodedText.Encode("absoluteHumidityGM3");
    private static readonly JsonEncodedText GasScorePercentProperty = JsonEncodedText.Encode("gasScorePercent");
    private static readonly JsonEncodedText PressureTrendHPa1hProperty = JsonEncodedText.Encode("pressureTrendHPa1h");
    private static readonly JsonEncodedText FieldsProperty = JsonEncodedText.Encode("fields");
    private static readonly JsonEncodedText QualityProperty = JsonEncodedText.Encode("quality");
    private static readonly JsonEncodedText IsWarmupProperty = JsonEncodedText.Encode("isWarmup");
    private static readonly JsonEncodedText ReadDurationMsProperty = JsonEncodedText.Encode("readDurationMs");

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ArrayBufferWriter<byte> _writeBuffer = new(256);
    private int _disposeState;

    private readonly ResolvedFallbackPath _path = ResolvePath(
        options.Value.JsonlFallbackPath,
        pathContext?.DataRootPath
    );

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        _lock.Wait();
        _lock.Release();
        _lock.Dispose();

        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeState, 1) != 0)
        {
            return;
        }

        await _lock.WaitAsync();
        _lock.Release();
        _lock.Dispose();

        GC.SuppressFinalize(this);
    }

    public async ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();

        await _lock.WaitAsync(cancellationToken);
        try
        {
            ThrowIfDisposed();

            _writeBuffer.Clear();
            FormatReading(reading, _writeBuffer);
            AppendNewLine(_writeBuffer);

            await using var stream = OpenStream();
            await stream.WriteAsync(_writeBuffer.WrittenMemory, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposeState) != 0, this);

    private static void FormatReading(ProcessedWeatherReading reading, IBufferWriter<byte> destination)
    {
        using var writer = new Utf8JsonWriter(destination);
        writer.WriteStartObject();
        writer.WriteString(StationIdProperty, reading.Endpoint.StationId);
        writer.WriteString(LocationProperty, reading.Endpoint.Location);
        WriteNullableDouble(writer, ElevationMProperty, reading.Endpoint.ElevationM);
        writer.WriteString(AdapterSerialProperty, reading.Endpoint.AdapterSerial);
        writer.WriteString(AdapterNameProperty, reading.Endpoint.AdapterName);
        writer.WriteNumber(I2cAddressProperty, reading.Endpoint.I2cAddress);
        writer.WriteString(SensorKindProperty, GetSensorKindName(reading.Endpoint.Kind));
        writer.WriteString(ObservedAtUtcProperty, reading.ObservedAtUtc);
        writer.WriteNumber(SampleIndexProperty, reading.SampleIndex);
        writer.WriteNumber(TemperatureCProperty, reading.TemperatureC);
        writer.WriteNumber(HumidityPercentProperty, reading.HumidityPercent);
        writer.WriteNumber(PressureHPaProperty, reading.PressureHPa);
        writer.WriteNumber(GasResistanceOhmsProperty, reading.GasResistanceOhms);
        writer.WriteNumber(DewPointCProperty, reading.DewPointC);
        writer.WriteNumber(AbsoluteHumidityGM3Property, reading.AbsoluteHumidityGM3);
        writer.WriteNumber(GasScorePercentProperty, reading.GasScorePercent);
        WriteNullableDouble(writer, PressureTrendHPa1hProperty, reading.PressureTrendHPa1h);
        writer.WriteNumber(FieldsProperty, (int)reading.Fields);
        writer.WriteString(QualityProperty, GetReadingQualityName(reading.Quality));
        writer.WriteBoolean(IsWarmupProperty, reading.IsWarmup);
        writer.WriteNumber(ReadDurationMsProperty, reading.ReadDurationMs);
        writer.WriteEndObject();
    }

    private static void AppendNewLine(IBufferWriter<byte> destination)
    {
        Span<byte> span = destination.GetSpan(1);
        span[0] = (byte)'\n';
        destination.Advance(1);
    }

    private static ResolvedFallbackPath ResolvePath(string path, string? dataRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        string resolvedDataRootPath = string.IsNullOrWhiteSpace(dataRootPath)
            ? Directory.GetCurrentDirectory()
            : dataRootPath;
        string filePath = MeteoStationPathResolver.ResolvePath(path, resolvedDataRootPath);
        return new(filePath, Path.GetDirectoryName(filePath));
    }

    private FileStream OpenStream()
    {
        if (!string.IsNullOrEmpty(_path.DirectoryPath))
        {
            Directory.CreateDirectory(_path.DirectoryPath);
        }

        return new FileStream(
            _path.FilePath,
            new FileStreamOptions
            {
                Mode = FileMode.Append,
                Access = FileAccess.Write,
                Share = FileShare.Read,
                BufferSize = 4096,
                Options = FileOptions.Asynchronous,
            }
        );
    }

    private static void WriteNullableDouble(Utf8JsonWriter writer, JsonEncodedText propertyName, double? value)
    {
        if (value is double number)
        {
            writer.WriteNumber(propertyName, number);
            return;
        }

        writer.WriteNull(propertyName);
    }

    private static string GetSensorKindName(MeteoStation.Abstractions.Hardware.SensorKind sensorKind) =>
        sensorKind switch
        {
            MeteoStation.Abstractions.Hardware.SensorKind.Bme680 => "Bme680",
            _ => "Unknown",
        };

    private static string GetReadingQualityName(MeteoStation.Abstractions.Telemetry.ReadingQuality quality) =>
        quality switch
        {
            MeteoStation.Abstractions.Telemetry.ReadingQuality.Good => "Good",
            MeteoStation.Abstractions.Telemetry.ReadingQuality.Warmup => "Warmup",
            MeteoStation.Abstractions.Telemetry.ReadingQuality.Partial => "Partial",
            MeteoStation.Abstractions.Telemetry.ReadingQuality.Suspicious => "Suspicious",
            MeteoStation.Abstractions.Telemetry.ReadingQuality.Failed => "Failed",
            _ => "Unknown",
        };

    private readonly record struct ResolvedFallbackPath(string FilePath, string? DirectoryPath);
}
