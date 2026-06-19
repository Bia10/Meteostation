namespace MeteoStation.Abstractions.Telemetry;

[Flags]
public enum ReadingFieldFlags : byte
{
    None = 0,
    Temperature = 1,
    Humidity = 2,
    Pressure = 4,
    GasResistance = 8,
}

public static class ReadingFieldFlagsExtensions
{
    public static bool Includes(this ReadingFieldFlags fields, ReadingFieldFlags flag) => (fields & flag) == flag;
}
