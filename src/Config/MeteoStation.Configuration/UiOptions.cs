namespace MeteoStation.Configuration;

public sealed class UiOptions
{
    public int StatusSnapshotSeconds { get; set; } = 5;
    public int ChartSnapshotSeconds { get; set; } = 1;
    public bool TextGlowEnabled { get; set; } = true;
}
