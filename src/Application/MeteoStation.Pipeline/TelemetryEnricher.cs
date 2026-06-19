using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Meterology;

namespace MeteoStation.Pipeline;

public sealed class TelemetryEnricher(ITelemetryValidator validator) : ITelemetryEnricher
{
    public ProcessedWeatherReading Enrich(
        SensorEndpoint endpoint,
        in RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        double? pressureTrendHPa1h
    )
    {
        ReadingQuality quality = validator.Validate(raw, isWarmup);
        var meterology = MeterologyCalculator.Calculate(raw.ToMeterologyInput());

        return new ProcessedWeatherReading(
            endpoint,
            raw.ObservedAtUtc,
            sampleIndex,
            raw.TemperatureC,
            raw.HumidityPercent,
            raw.PressureHPa,
            raw.GasResistanceOhms,
            meterology.DewPointC ?? 0.0,
            meterology.AbsoluteHumidityGM3 ?? 0.0,
            GasScorePercent: meterology.GasScorePercent ?? 0.0,
            PressureTrendHPa1h: pressureTrendHPa1h,
            raw.Fields,
            quality,
            isWarmup,
            raw.ReadDurationMs
        );
    }
}
