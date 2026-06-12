namespace MeteoStation.Abstractions.Status;

public enum SensorState : byte
{
    Unknown = 0,
    Healthy = 1,
    Warmup = 2,
    Degraded = 3,
    Offline = 4,
    Missing = 5,
}
