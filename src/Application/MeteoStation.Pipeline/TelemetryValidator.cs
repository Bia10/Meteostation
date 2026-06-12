using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public sealed class TelemetryValidator : ITelemetryValidator
{
    public ReadingQuality Validate(in RawBme680Reading raw, bool isWarmup)
    {
        if (raw.Fields == ReadingFieldFlags.None)
        {
            return ReadingQuality.Failed;
        }

        if (!raw.HasTemperature || !raw.HasHumidity || !raw.HasPressure)
        {
            return ReadingQuality.Partial;
        }

        if (
            raw.TemperatureC is < -40 or > 85
            || raw.HumidityPercent is < 0 or > 100
            || raw.PressureHPa is < 850 or > 1100
        )
        {
            return ReadingQuality.Suspicious;
        }

        if (isWarmup)
        {
            return ReadingQuality.Warmup;
        }

        return ReadingQuality.Good;
    }
}
