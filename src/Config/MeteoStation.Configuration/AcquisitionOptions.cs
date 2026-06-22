namespace MeteoStation.Configuration;

public sealed class AcquisitionOptions
{
    public int DefaultPeriodMs { get; set; } = 2_000;
    public uint DefaultI2cFrequencyKHz { get; set; } = 100;
    public int WarmupSeconds { get; set; } = 180;
    public int MaxConcurrentAdapters { get; set; } = 3;
    public int AdapterRetrySeconds { get; set; } = 15;
    public bool AutoDiscoverHardware { get; set; } = true;
}
