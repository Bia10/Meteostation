using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public interface ITelemetryPipeline
{
    ValueTask ProcessAsync(
        SensorEndpoint endpoint,
        RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        CancellationToken cancellationToken
    );
}
