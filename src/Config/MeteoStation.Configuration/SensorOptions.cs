namespace MeteoStation.Configuration;

public sealed class SensorOptions
{
    public string StationId { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Kind { get; set; } = "BME680";
    public string Address { get; set; } = "0x76";
}
