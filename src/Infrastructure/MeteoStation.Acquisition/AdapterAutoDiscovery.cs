using System.Text;
using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Configuration;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace MeteoStation.Acquisition;

public sealed class AdapterAutoDiscovery(
    IAdapterHardwareProvider hardwareProvider,
    IWeatherSensorFactory sensorFactory,
    ILogger<AdapterAutoDiscovery> logger
)
{
    private static readonly TimeSpan ControllerSettleDelay = TimeSpan.FromMilliseconds(20);
    private static readonly string NoResponsiveSensorMessage =
        $"Adapter is connected, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}.";

    private readonly IAdapterHardwareProvider _hardwareProvider = hardwareProvider;
    private readonly IWeatherSensorFactory _sensorFactory = sensorFactory;
    private readonly ILogger<AdapterAutoDiscovery> _logger = logger;
    private readonly Lock _stateLock = new();
    private AdapterOptions[] _cachedAdapters = [];
    private Dictionary<string, AdapterHardwareStatus> _cachedHardwareStatuses = new(StringComparer.OrdinalIgnoreCase);
    private long _revision;

    public long Revision
    {
        get
        {
            lock (_stateLock)
            {
                return _revision;
            }
        }
    }

    public MeteoStationOptions ApplyCached(MeteoStationOptions options)
    {
        if (!options.Acquisition.AutoDiscoverHardware)
        {
            return options;
        }

        AdapterOptions[] cachedAdapters;
        lock (_stateLock)
        {
            cachedAdapters = CloneAdapters(_cachedAdapters);
        }

        return MergeOptions(options, cachedAdapters);
    }

    public AdapterHardwareStatus GetCachedHardwareStatus(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return AdapterHardwareStatus.Unknown;
        }

        lock (_stateLock)
        {
            return _cachedHardwareStatuses.TryGetValue(serial.Trim(), out var status)
                ? status
                : AdapterHardwareStatus.Unknown;
        }
    }

    public async ValueTask<MeteoStationOptions> UpdateAndApplyAsync(
        MeteoStationOptions options,
        IReadOnlyList<AdapterIdentity> devices,
        IReadOnlyCollection<string> activeSerials,
        CancellationToken cancellationToken
    )
    {
        if (!options.Acquisition.AutoDiscoverHardware)
        {
            lock (_stateLock)
            {
                bool hadCachedState = _cachedAdapters.Length != 0 || _cachedHardwareStatuses.Count != 0;
                _cachedAdapters = [];
                _cachedHardwareStatuses = new Dictionary<string, AdapterHardwareStatus>(
                    StringComparer.OrdinalIgnoreCase
                );
                if (hadCachedState)
                {
                    _revision++;
                }
            }

            return options;
        }

        await RefreshCacheAsync(options, devices, activeSerials, cancellationToken);
        return ApplyCached(options);
    }

    private async ValueTask RefreshCacheAsync(
        MeteoStationOptions options,
        IReadOnlyList<AdapterIdentity> devices,
        IReadOnlyCollection<string> activeSerials,
        CancellationToken cancellationToken
    )
    {
        var activeSerialSet = new HashSet<string>(activeSerials, StringComparer.OrdinalIgnoreCase);
        var configuredAdapters = new Dictionary<string, AdapterOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in options.Adapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                configuredAdapters[adapter.Serial] = adapter;
            }
        }

        AdapterOptions[] cachedAdapters;
        Dictionary<string, AdapterHardwareStatus> cachedHardwareStatuses;
        lock (_stateLock)
        {
            cachedAdapters = CloneAdapters(_cachedAdapters);
            cachedHardwareStatuses = new Dictionary<string, AdapterHardwareStatus>(
                _cachedHardwareStatuses,
                StringComparer.OrdinalIgnoreCase
            );
        }

        var cachedBySerial = new Dictionary<string, AdapterOptions>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in cachedAdapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                cachedBySerial[adapter.Serial] = adapter;
            }
        }

        var refreshedAdapters = new List<AdapterOptions>(devices.Count);
        var refreshedHardwareStatuses = new Dictionary<string, AdapterHardwareStatus>(
            devices.Count,
            StringComparer.OrdinalIgnoreCase
        );
        for (int deviceIndex = 0; deviceIndex < devices.Count; deviceIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var device = devices[deviceIndex];
            if (string.IsNullOrWhiteSpace(device.Serial))
            {
                continue;
            }

            configuredAdapters.TryGetValue(device.Serial, out var configuredAdapter);
            if (activeSerialSet.Contains(device.Serial))
            {
                if (cachedBySerial.TryGetValue(device.Serial, out var cached))
                {
                    refreshedAdapters.Add(CloneAdapter(cached));
                }

                refreshedHardwareStatuses[device.Serial] = cachedHardwareStatuses.TryGetValue(
                    device.Serial,
                    out var cachedStatus
                )
                    ? cachedStatus
                    : new AdapterHardwareStatus(true, 0, "available", null);
                continue;
            }

            var discoveredAdapter = await TryDiscoverAdapterAsync(
                options,
                device,
                configuredAdapter,
                cancellationToken
            );
            if (discoveredAdapter.Adapter is not null)
            {
                refreshedAdapters.Add(discoveredAdapter.Adapter);
            }

            refreshedHardwareStatuses[device.Serial] = discoveredAdapter.HardwareStatus;
        }

        lock (_stateLock)
        {
            _cachedAdapters = [.. refreshedAdapters];
            _cachedHardwareStatuses = refreshedHardwareStatuses;
            _revision++;
        }
    }

    private async ValueTask<DiscoveredAdapterResult> TryDiscoverAdapterAsync(
        MeteoStationOptions options,
        AdapterIdentity device,
        AdapterOptions? configuredAdapter,
        CancellationToken cancellationToken
    )
    {
        string adapterName = BuildAdapterName(device);
        try
        {
            using var adapter = _hardwareProvider.OpenAdapter(device.Serial);
            uint frequencyKHz = configuredAdapter?.I2cFrequencyKHz ?? options.Acquisition.DefaultI2cFrequencyKHz;
            adapter.I2cBusFrequencyKbps = frequencyKHz;
            await adapter.ResetControllerAsync(cancellationToken);
            adapter.I2cBusFrequencyKbps = frequencyKHz;
            await Task.Delay(ControllerSettleDelay, cancellationToken);

            var sensors = CreateDiscoveredSensors(adapter, device.Serial);
            if (sensors.Length == 0)
            {
                _logger.ZLogWarning(
                    $"Detected adapter {device.Serial}, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}."
                );
                return new DiscoveredAdapterResult(
                    CreateAdapterOptions(adapterName, device.Serial, configuredAdapter, []),
                    new AdapterHardwareStatus(true, 0, "sensor-unavailable", NoResponsiveSensorMessage)
                );
            }

            _logger.ZLogInformation($"Auto-discovered {sensors.Length} BME680 sensor(s) on adapter {device.Serial}.");

            return new DiscoveredAdapterResult(
                CreateAdapterOptions(adapterName, device.Serial, configuredAdapter, sensors),
                new AdapterHardwareStatus(true, sensors.Length, "available", null)
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                $"Auto-discovery probe failed for adapter {device.Serial}. Adapter will remain visible without detected sensors: {ex.Message}"
            );
            return new DiscoveredAdapterResult(
                CreateAdapterOptions(adapterName, device.Serial, configuredAdapter, []),
                new AdapterHardwareStatus(true, 0, "probe-failed", $"Adapter probe failed: {ex.Message}")
            );
        }
    }

    private SensorOptions[] CreateDiscoveredSensors(IAdapterDevice adapter, string serial)
    {
        var sensors = new List<SensorOptions>(Bme680Hardware.KnownI2cAddresses.Length);
        foreach (byte address in Bme680Hardware.KnownI2cAddresses)
        {
            if (!_sensorFactory.TryDetect(adapter, address))
            {
                continue;
            }

            sensors.Add(
                new SensorOptions
                {
                    StationId = CreateStationId(serial, address),
                    Location = BuildSensorLocation(address),
                    ElevationM = null,
                    Kind = Bme680Hardware.CanonicalKind,
                    Address = Bme680Hardware.FormatHexAddress(address),
                }
            );
        }

        return [.. sensors];
    }

    private static MeteoStationOptions MergeOptions(MeteoStationOptions options, AdapterOptions[] discoveredAdapters)
    {
        var discoveredBySerial = new Dictionary<string, AdapterOptions>(
            discoveredAdapters.Length,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (var adapter in discoveredAdapters)
        {
            if (!string.IsNullOrWhiteSpace(adapter.Serial))
            {
                discoveredBySerial[adapter.Serial] = adapter;
            }
        }

        var mergedAdapters = new List<AdapterOptions>(options.Adapters.Length + discoveredAdapters.Length);
        foreach (var configuredAdapter in options.Adapters)
        {
            if (
                !string.IsNullOrWhiteSpace(configuredAdapter.Serial)
                && discoveredBySerial.TryGetValue(configuredAdapter.Serial, out var discoveredAdapter)
            )
            {
                mergedAdapters.Add(MergeAdapter(configuredAdapter, discoveredAdapter));
                discoveredBySerial.Remove(configuredAdapter.Serial);
                continue;
            }

            if (options.Acquisition.AutoDiscoverHardware && configuredAdapter.Sensors.Length == 0)
            {
                continue;
            }

            mergedAdapters.Add(NormalizeConfiguredAdapter(configuredAdapter));
        }

        foreach (var discoveredAdapter in discoveredAdapters)
        {
            if (string.IsNullOrWhiteSpace(discoveredAdapter.Serial))
            {
                continue;
            }

            if (!discoveredBySerial.ContainsKey(discoveredAdapter.Serial))
            {
                continue;
            }

            mergedAdapters.Add(CloneAdapter(discoveredAdapter));
        }

        return new MeteoStationOptions
        {
            Storage = options.Storage,
            Acquisition = options.Acquisition,
            Rules = options.Rules,
            Ui = options.Ui,
            Adapters = [.. mergedAdapters],
        };
    }

    private static AdapterOptions MergeAdapter(AdapterOptions configuredAdapter, AdapterOptions discoveredAdapter)
    {
        var mergedSensors = new List<SensorOptions>(
            configuredAdapter.Sensors.Length + discoveredAdapter.Sensors.Length
        );
        var discoveredSensorsByAddress = new Dictionary<byte, SensorOptions>();
        foreach (var sensor in discoveredAdapter.Sensors)
        {
            if (OptionsValidation.TryParseI2cAddress(sensor.Address, out byte address))
            {
                discoveredSensorsByAddress[address] = sensor;
            }
        }

        foreach (var sensor in configuredAdapter.Sensors)
        {
            if (OptionsValidation.TryParseI2cAddress(sensor.Address, out byte address))
            {
                discoveredSensorsByAddress.TryGetValue(address, out var discoveredSensor);
                mergedSensors.Add(CreateCanonicalSensor(configuredAdapter.Serial, address, sensor, discoveredSensor));
                discoveredSensorsByAddress.Remove(address);
                continue;
            }

            mergedSensors.Add(CloneSensor(sensor));
        }

        foreach (var sensor in discoveredAdapter.Sensors)
        {
            if (OptionsValidation.TryParseI2cAddress(sensor.Address, out byte address))
            {
                if (!discoveredSensorsByAddress.ContainsKey(address))
                {
                    continue;
                }

                mergedSensors.Add(CreateCanonicalSensor(discoveredAdapter.Serial, address, discoveredSensor: sensor));
                discoveredSensorsByAddress.Remove(address);
                continue;
            }

            mergedSensors.Add(CloneSensor(sensor));
        }

        return new AdapterOptions
        {
            Name = string.IsNullOrWhiteSpace(discoveredAdapter.Name) ? configuredAdapter.Name : discoveredAdapter.Name,
            Serial = configuredAdapter.Serial,
            I2cFrequencyKHz = configuredAdapter.I2cFrequencyKHz,
            PeriodMs = configuredAdapter.PeriodMs,
            Sensors = [.. mergedSensors],
        };
    }

    private static AdapterOptions NormalizeConfiguredAdapter(AdapterOptions configuredAdapter)
    {
        var sensors = new List<SensorOptions>(configuredAdapter.Sensors.Length);
        for (int sensorIndex = 0; sensorIndex < configuredAdapter.Sensors.Length; sensorIndex++)
        {
            var sensor = configuredAdapter.Sensors[sensorIndex];
            if (OptionsValidation.TryParseI2cAddress(sensor.Address, out byte address))
            {
                sensors.Add(CreateCanonicalSensor(configuredAdapter.Serial, address, sensor));
                continue;
            }

            sensors.Add(CloneSensor(sensor));
        }

        return new AdapterOptions
        {
            Name = BuildAdapterName(configuredAdapter.Serial),
            Serial = configuredAdapter.Serial,
            I2cFrequencyKHz = configuredAdapter.I2cFrequencyKHz,
            PeriodMs = configuredAdapter.PeriodMs,
            Sensors = [.. sensors],
        };
    }

    private static AdapterOptions CloneAdapter(AdapterOptions adapter) =>
        new()
        {
            Name = adapter.Name,
            Serial = adapter.Serial,
            I2cFrequencyKHz = adapter.I2cFrequencyKHz,
            PeriodMs = adapter.PeriodMs,
            Sensors = CloneSensors(adapter.Sensors),
        };

    private static AdapterOptions[] CloneAdapters(AdapterOptions[] adapters)
    {
        if (adapters.Length == 0)
        {
            return [];
        }

        var clones = new AdapterOptions[adapters.Length];
        for (int adapterIndex = 0; adapterIndex < adapters.Length; adapterIndex++)
        {
            clones[adapterIndex] = CloneAdapter(adapters[adapterIndex]);
        }

        return clones;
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
            clones[sensorIndex] = CloneSensor(sensors[sensorIndex]);
        }

        return clones;
    }

    private static SensorOptions CloneSensor(SensorOptions sensor) =>
        new()
        {
            StationId = sensor.StationId,
            Location = sensor.Location,
            ElevationM = sensor.ElevationM,
            Kind = sensor.Kind,
            Address = sensor.Address,
        };

    private static AdapterOptions CreateAdapterOptions(
        string adapterName,
        string serial,
        AdapterOptions? configuredAdapter,
        SensorOptions[] sensors
    ) =>
        new()
        {
            Name = adapterName,
            Serial = serial,
            I2cFrequencyKHz = configuredAdapter?.I2cFrequencyKHz,
            PeriodMs = configuredAdapter?.PeriodMs,
            Sensors = sensors,
        };

    private static string BuildAdapterName(AdapterIdentity device)
    {
        string baseName = string.IsNullOrWhiteSpace(device.Name) ? "FT232H" : device.Name.Trim();
        return $"{baseName} {device.Serial}";
    }

    private static string BuildAdapterName(string serial) => $"FT232H {serial.Trim()}";

    private static string CreateStationId(string serial, byte address) =>
        $"auto-bme680-{CreateSlug(serial)}-{address:x2}";

    private static string BuildSensorLocation(byte address) => Bme680Hardware.FormatSensorLocation(address);

    private static string CreateSlug(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }

        var builder = new StringBuilder(value.Length);
        bool previousWasDash = false;
        foreach (char ch in value)
        {
            char normalized = char.ToLowerInvariant(ch);
            if ((normalized >= 'a' && normalized <= 'z') || (normalized >= '0' && normalized <= '9'))
            {
                builder.Append(normalized);
                previousWasDash = false;
                continue;
            }

            if (!previousWasDash && builder.Length > 0)
            {
                builder.Append('-');
                previousWasDash = true;
            }
        }

        if (builder.Length == 0)
        {
            return "unknown";
        }

        return builder[^1] == '-' ? builder.ToString(0, builder.Length - 1) : builder.ToString();
    }

    private static SensorOptions CreateCanonicalSensor(
        string serial,
        byte address,
        SensorOptions? configuredSensor = null,
        SensorOptions? discoveredSensor = null
    ) =>
        new()
        {
            StationId = CreateStationId(serial, address),
            Location = BuildSensorLocation(address),
            ElevationM = configuredSensor?.ElevationM ?? discoveredSensor?.ElevationM,
            Kind = Bme680Hardware.CanonicalKind,
            Address = Bme680Hardware.FormatHexAddress(address),
        };

    private readonly record struct DiscoveredAdapterResult(
        AdapterOptions? Adapter,
        AdapterHardwareStatus HardwareStatus
    );
}
