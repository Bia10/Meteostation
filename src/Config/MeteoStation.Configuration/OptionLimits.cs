namespace MeteoStation.Configuration;

public readonly record struct IntOptionLimit(int Min, int Max, int Step);

public readonly record struct DoubleOptionLimit(double Min, double Max, double Step);

public static class MeteoStationOptionLimits
{
    public static readonly IntOptionLimit StorageRetentionDays = new(1, 36_500, 1);
    public static readonly IntOptionLimit AcquisitionPeriodMs = new(250, 600_000, 50);
    public static readonly IntOptionLimit WarmupSeconds = new(0, 3_600, 5);
    public static readonly IntOptionLimit MaxConcurrentAdapters = new(1, 32, 1);
    public static readonly IntOptionLimit AdapterRetrySeconds = new(1, 3_600, 1);
    public static readonly IntOptionLimit ConfiguredBme680SensorsPerAdapter = new(1, 2, 1);
    public static readonly IntOptionLimit LiveUiCadenceSeconds = new(1, 3_600, 1);
    public static readonly DoubleOptionLimit FrostWarningC = new(-80.0, 80.0, 0.1);
    public static readonly DoubleOptionLimit HighHumidityPercent = new(0.0, 100.0, 0.1);
    public static readonly DoubleOptionLimit PressureDropHPaPerHour = new(-100.0, 0.0, 0.1);
    public static readonly IntOptionLimit OfflineMultiplier = new(1, 100, 1);
    public static readonly DoubleOptionLimit SensorElevationM = new(-500.0, 9_000.0, 0.1);
}
