using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public sealed class TelemetryEnricher : ITelemetryEnricher
{
    private readonly ITelemetryValidator _validator;

    public TelemetryEnricher(ITelemetryValidator validator)
    {
        _validator = validator;
    }

    public ProcessedWeatherReading Enrich(
        SensorEndpoint endpoint,
        in RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        double? pressureTrendHPa1h
    )
    {
        ReadingQuality quality = _validator.Validate(raw, isWarmup);

        double dewPoint =
            raw.HasTemperature && raw.HasHumidity
                ? DewPointCalculator.CalculateC(raw.TemperatureC, raw.HumidityPercent)
                : 0;

        double absoluteHumidity =
            raw.HasTemperature && raw.HasHumidity
                ? AbsoluteHumidityCalculator.CalculateGM3(raw.TemperatureC, raw.HumidityPercent)
                : 0;

        double gasScore =
            raw.HasGasResistance && raw.HasHumidity
                ? GasScoreCalculator.CalculatePercent(raw.GasResistanceOhms, raw.HumidityPercent)
                : 0;

        return new ProcessedWeatherReading(
            endpoint,
            raw.ObservedAtUtc,
            sampleIndex,
            raw.TemperatureC,
            raw.HumidityPercent,
            raw.PressureHPa,
            raw.GasResistanceOhms,
            dewPoint,
            absoluteHumidity,
            GasScorePercent: gasScore,
            PressureTrendHPa1h: pressureTrendHPa1h,
            raw.Fields,
            quality,
            isWarmup,
            raw.ReadDurationMs
        );
    }
}
