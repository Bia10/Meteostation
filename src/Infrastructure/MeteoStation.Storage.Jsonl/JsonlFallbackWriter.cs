using System.Buffers;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bia.ValueBuffers;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Jsonl;

public sealed class JsonlFallbackWriter : IFallbackReadingStore, IDisposable
{
    private readonly string _path;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public JsonlFallbackWriter(IOptions<StorageOptions> options) => _path = options.Value.JsonlFallbackPath;

    public void Dispose()
    {
        _lock.Dispose();
    }

    public async ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
    {
        int maxByteCount = Encoding.UTF8.GetMaxByteCount(256);
        byte[] rentedBytes = ArrayPool<byte>.Shared.Rent(maxByteCount);

        try
        {
            int bytesWritten = FormatReading(reading, rentedBytes);

            await _lock.WaitAsync(cancellationToken);
            try
            {
                await using var stream = new FileStream(
                    _path,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.Read,
                    bufferSize: 4096,
                    useAsync: true
                );
                await stream.WriteAsync(rentedBytes.AsMemory(0, bytesWritten), cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rentedBytes);
        }
    }

    private static int FormatReading(ProcessedWeatherReading reading, Span<byte> destination)
    {
        Span<char> initialBuffer = stackalloc char[256];
        using var sb = new ValueStringBuilder(initialBuffer);

        sb.Append("{\"stationId\":\"");
        sb.Append(reading.Endpoint.StationId);
        sb.Append("\",\"observedAtUtc\":\"");
        sb.Append(reading.ObservedAtUtc, "O", CultureInfo.InvariantCulture);
        sb.Append("\",\"temperatureC\":");
        sb.Append(reading.TemperatureC, "0.000", CultureInfo.InvariantCulture);
        sb.Append(",\"humidityPercent\":");
        sb.Append(reading.HumidityPercent, "0.000", CultureInfo.InvariantCulture);
        sb.Append(",\"pressureHPa\":");
        sb.Append(reading.PressureHPa, "0.000", CultureInfo.InvariantCulture);
        sb.Append("}\n");

        return System.Text.Encoding.UTF8.GetBytes(sb.WrittenSpan, destination);
    }
}
