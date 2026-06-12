namespace MeteoStation.Abstractions.Telemetry;

public enum ReadingQuality : byte
{
    Good = 0,
    Warmup = 1,
    Partial = 2,
    Suspicious = 3,
    Failed = 4,
}
