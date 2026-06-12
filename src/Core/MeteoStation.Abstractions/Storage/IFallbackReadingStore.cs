using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Abstractions.Storage;

public interface IFallbackReadingStore
{
    ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken);
}
