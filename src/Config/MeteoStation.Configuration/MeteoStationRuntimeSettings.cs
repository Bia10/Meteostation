namespace MeteoStation.Configuration;

public sealed class MeteoStationRuntimeSettings
{
    public AcquisitionOptions Acquisition { get; set; } = new();
    public RuleOptions Rules { get; set; } = new();
    public UiOptions Ui { get; set; } = new();
    public RuntimeAdapterSettings[] Adapters { get; set; } = [];

    public static MeteoStationRuntimeSettings FromOptions(MeteoStationOptions options) =>
        new()
        {
            Acquisition = Clone(options.Acquisition),
            Rules = Clone(options.Rules),
            Ui = Clone(options.Ui),
            Adapters =
            [
                .. options.Adapters.Select(static adapter => new RuntimeAdapterSettings
                {
                    Name = adapter.Name,
                    Serial = adapter.Serial,
                    I2cFrequencyKHz = adapter.I2cFrequencyKHz,
                    PeriodMs = adapter.PeriodMs,
                }),
            ],
        };

    public MeteoStationRuntimeSettings Clone() =>
        new()
        {
            Acquisition = Clone(Acquisition),
            Rules = Clone(Rules),
            Ui = Clone(Ui),
            Adapters = [.. Adapters.Select(Clone)],
        };

    public MeteoStationOptions ApplyTo(MeteoStationOptions options)
    {
        Dictionary<string, RuntimeAdapterSettings> adaptersBySerial = new(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in Adapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                adaptersBySerial[adapter.Serial] = adapter;
            }
        }

        return new MeteoStationOptions
        {
            Storage = Clone(options.Storage),
            Acquisition = Clone(Acquisition),
            Rules = Clone(Rules),
            Ui = Clone(Ui),
            Adapters =
            [
                .. options.Adapters.Select(adapter =>
                {
                    adaptersBySerial.TryGetValue(adapter.Serial, out var runtime);
                    return new AdapterOptions
                    {
                        Name = string.IsNullOrWhiteSpace(runtime?.Name) ? adapter.Name : runtime.Name,
                        Serial = adapter.Serial,
                        I2cFrequencyKHz = runtime?.I2cFrequencyKHz ?? adapter.I2cFrequencyKHz,
                        PeriodMs = runtime?.PeriodMs ?? adapter.PeriodMs,
                        Sensors = [.. adapter.Sensors.Select(Clone)],
                    };
                }),
            ],
        };
    }

    public static AcquisitionOptions Clone(AcquisitionOptions options) =>
        new()
        {
            DefaultPeriodMs = options.DefaultPeriodMs,
            DefaultI2cFrequencyKHz = options.DefaultI2cFrequencyKHz,
            WarmupSeconds = options.WarmupSeconds,
            MaxConcurrentAdapters = options.MaxConcurrentAdapters,
            AdapterRetrySeconds = options.AdapterRetrySeconds,
        };

    public static RuleOptions Clone(RuleOptions options) =>
        new()
        {
            FrostWarningC = options.FrostWarningC,
            HighHumidityPercent = options.HighHumidityPercent,
            PressureDropHPaPerHour = options.PressureDropHPaPerHour,
            OfflineMultiplier = options.OfflineMultiplier,
        };

    public static UiOptions Clone(UiOptions options) =>
        new()
        {
            StatusSnapshotSeconds = options.StatusSnapshotSeconds,
            ChartSnapshotSeconds = options.ChartSnapshotSeconds,
            TextGlowEnabled = options.TextGlowEnabled,
        };

    private static StorageOptions Clone(StorageOptions options) =>
        new()
        {
            ConnectionString = options.ConnectionString,
            JsonlFallbackPath = options.JsonlFallbackPath,
            RetentionDays = options.RetentionDays,
        };

    private static SensorOptions Clone(SensorOptions options) =>
        new()
        {
            StationId = options.StationId,
            Location = options.Location,
            ElevationM = options.ElevationM,
            Kind = options.Kind,
            Address = options.Address,
        };

    private static RuntimeAdapterSettings Clone(RuntimeAdapterSettings options) =>
        new()
        {
            Name = options.Name,
            Serial = options.Serial,
            I2cFrequencyKHz = options.I2cFrequencyKHz,
            PeriodMs = options.PeriodMs,
        };
}

public sealed class RuntimeAdapterSettings
{
    public string Name { get; set; } = string.Empty;
    public string Serial { get; set; } = string.Empty;
    public uint? I2cFrequencyKHz { get; set; }
    public int? PeriodMs { get; set; }
}
