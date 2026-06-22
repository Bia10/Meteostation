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
            Adapters = CloneRuntimeAdapters(options.Adapters),
        };

    public MeteoStationRuntimeSettings Clone() =>
        new()
        {
            Acquisition = Clone(Acquisition),
            Rules = Clone(Rules),
            Ui = Clone(Ui),
            Adapters = CloneRuntimeAdapters(Adapters),
        };

    public MeteoStationOptions ApplyTo(MeteoStationOptions options)
    {
        return new MeteoStationOptions
        {
            Storage = Clone(options.Storage),
            Acquisition = Clone(Acquisition),
            Rules = Clone(Rules),
            Ui = Clone(Ui),
            Adapters = ApplyAdapters(options.Adapters, Adapters),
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
            AutoDiscoverHardware = options.AutoDiscoverHardware,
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

    private static RuntimeAdapterSettings[] CloneRuntimeAdapters(AdapterOptions[] adapters)
    {
        if (adapters.Length == 0)
        {
            return [];
        }

        var clones = new RuntimeAdapterSettings[adapters.Length];
        for (int adapterIndex = 0; adapterIndex < adapters.Length; adapterIndex++)
        {
            var adapter = adapters[adapterIndex];
            clones[adapterIndex] = new RuntimeAdapterSettings
            {
                Name = adapter.Name,
                Serial = adapter.Serial,
                I2cFrequencyKHz = adapter.I2cFrequencyKHz,
                PeriodMs = adapter.PeriodMs,
            };
        }

        return clones;
    }

    private static RuntimeAdapterSettings[] CloneRuntimeAdapters(RuntimeAdapterSettings[] adapters)
    {
        if (adapters.Length == 0)
        {
            return [];
        }

        var clones = new RuntimeAdapterSettings[adapters.Length];
        for (int adapterIndex = 0; adapterIndex < adapters.Length; adapterIndex++)
        {
            clones[adapterIndex] = Clone(adapters[adapterIndex]);
        }

        return clones;
    }

    private static AdapterOptions[] ApplyAdapters(AdapterOptions[] adapters, RuntimeAdapterSettings[] runtimeAdapters)
    {
        if (adapters.Length == 0)
        {
            return [];
        }

        var applied = new AdapterOptions[adapters.Length];
        for (int adapterIndex = 0; adapterIndex < adapters.Length; adapterIndex++)
        {
            var adapter = adapters[adapterIndex];
            RuntimeAdapterSettings? runtime = FindRuntimeAdapter(runtimeAdapters, adapter.Serial);
            applied[adapterIndex] = new AdapterOptions
            {
                Name = string.IsNullOrWhiteSpace(runtime?.Name) ? adapter.Name : runtime.Name,
                Serial = adapter.Serial,
                I2cFrequencyKHz = runtime?.I2cFrequencyKHz ?? adapter.I2cFrequencyKHz,
                PeriodMs = runtime?.PeriodMs ?? adapter.PeriodMs,
                Sensors = CloneSensors(adapter.Sensors),
            };
        }

        return applied;
    }

    private static RuntimeAdapterSettings? FindRuntimeAdapter(RuntimeAdapterSettings[] adapters, string serial)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return null;
        }

        for (int adapterIndex = adapters.Length - 1; adapterIndex >= 0; adapterIndex--)
        {
            var adapter = adapters[adapterIndex];
            if (string.Equals(adapter.Serial, serial, StringComparison.OrdinalIgnoreCase))
            {
                return adapter;
            }
        }

        return null;
    }

    private static SensorOptions[] CloneSensors(SensorOptions[] sensors)
    {
        if (sensors.Length == 0)
        {
            return [];
        }

        var clones = new SensorOptions[sensors.Length];
        for (int sensorIndex = 0; sensorIndex < sensors.Length; sensorIndex++)
        {
            clones[sensorIndex] = Clone(sensors[sensorIndex]);
        }

        return clones;
    }
}

public sealed class RuntimeAdapterSettings
{
    public string Name { get; set; } = string.Empty;
    public string Serial { get; set; } = string.Empty;
    public uint? I2cFrequencyKHz { get; set; }
    public int? PeriodMs { get; set; }
}
