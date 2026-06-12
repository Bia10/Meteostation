namespace MeteoStation.Configuration;

public sealed class RuleOptions
{
    public double FrostWarningC { get; set; } = 1.0;
    public double HighHumidityPercent { get; set; } = 70.0;
    public double PressureDropHPaPerHour { get; set; } = -2.0;
    public int OfflineMultiplier { get; set; } = 3;
}
