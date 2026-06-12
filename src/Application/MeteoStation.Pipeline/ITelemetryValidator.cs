using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public interface ITelemetryValidator
{
    ReadingQuality Validate(in RawBme680Reading raw, bool isWarmup);
}
