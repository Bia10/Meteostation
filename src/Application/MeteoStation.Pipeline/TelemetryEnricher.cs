using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Meteorology;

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
        var meteorology = MeteorologyCalculator.Calculate(raw.ToMeteorologyInput());

        return new ProcessedWeatherReading(
            endpoint,
            raw.ObservedAtUtc,
            sampleIndex,
            raw.TemperatureC,
            raw.HumidityPercent,
            raw.PressureHPa,
            raw.GasResistanceOhms,
            meteorology.DewPointC ?? 0.0,
            meteorology.AbsoluteHumidityGM3 ?? 0.0,
            GasScorePercent: meteorology.GasScorePercent ?? 0.0,
            PressureTrendHPa1h: pressureTrendHPa1h,
            raw.Fields,
            quality,
            isWarmup,
            raw.ReadDurationMs
        );
    }
}
