namespace MeteoStation.Configuration;

public sealed class AdapterOptions
{
    public string Name { get; set; } = string.Empty;
    public string Serial { get; set; } = string.Empty;
    public uint? I2cFrequencyKHz { get; set; }
    public int? PeriodMs { get; set; }
    public SensorOptions[] Sensors { get; set; } = [];
}
