using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Pipeline;

public interface ISensorAnomalyGate
{
    SensorAnomalyAssessment Assess(string stationId, in ProcessedWeatherReading reading);
}

public readonly record struct SensorAnomalyAssessment(ReadingQuality Quality, string? Reason)
{
    public bool Downgraded => Reason is not null;

    public static SensorAnomalyAssessment Pass(ReadingQuality quality) => new(quality, null);
}
