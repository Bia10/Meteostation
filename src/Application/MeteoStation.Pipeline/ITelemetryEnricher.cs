using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public interface ITelemetryEnricher
{
    ProcessedWeatherReading Enrich(
        SensorEndpoint endpoint,
        in RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        double? pressureTrendHPa1h
    );
}
