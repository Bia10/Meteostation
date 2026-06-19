using System.Globalization;

namespace MeteoStation.Configuration;

public static class OptionsValidation
{
    private static readonly uint[] SupportedI2cRatesKHz = [100, 400, 1_000, 3_400];

    public static byte ParseI2cAddress(string value)
    {
        if (TryParseI2cAddress(value, out byte address))
        {
            return address;
        }

        throw new FormatException($"'{value}' is not a valid I2C address.");
    }

    public static bool TryParseI2cAddress(string? value, out byte address)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return byte.TryParse(value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
        }

        return byte.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out address);
    }

    public static string[] Validate(MeteoStationOptions options)
    {
        List<string> errors = [];

        if (options.Adapters.Length == 0)
        {
            errors.Add("At least one adapter must be configured.");
        }

        ValidateStorage(options.Storage, errors);
        ValidateAcquisition(options.Acquisition, errors);
        ValidateRules(options.Rules, errors);
        ValidateUi(options.Ui, errors);

        foreach (var adapter in options.Adapters)
        {
            ValidateAdapter(adapter, errors);
        }

        return errors.Count == 0 ? [] : [.. errors];
    }

    private static void ValidateStorage(StorageOptions storage, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(storage.ConnectionString))
        {
            errors.Add("Storage connection string must be configured.");
        }

        if (string.IsNullOrWhiteSpace(storage.JsonlFallbackPath))
        {
            errors.Add("JSONL fallback path must be configured.");
        }

        if (storage.RetentionDays is < 1 or > 36_500)
        {
            errors.Add("Storage retention days must be between 1 and 36500.");
        }
    }

    private static void ValidateAcquisition(AcquisitionOptions acquisition, List<string> errors)
    {
        if (acquisition.DefaultPeriodMs is < 250 or > 600_000)
        {
            errors.Add("Default acquisition period must be between 250 and 600000 ms.");
        }

        if (!SupportedI2cRatesKHz.Contains(acquisition.DefaultI2cFrequencyKHz))
        {
            errors.Add("Default I2C bus mode must be one of 100, 400, 1000, or 3400 kHz.");
        }

        if (acquisition.WarmupSeconds is < 0 or > 3_600)
        {
            errors.Add("Warmup seconds must be between 0 and 3600.");
        }

        if (acquisition.MaxConcurrentAdapters is < 1 or > 32)
        {
            errors.Add("Max concurrent adapters must be between 1 and 32.");
        }

        if (acquisition.AdapterRetrySeconds is < 1 or > 3_600)
        {
            errors.Add("Adapter retry seconds must be between 1 and 3600.");
        }
    }

    private static void ValidateRules(RuleOptions rules, List<string> errors)
    {
        if (!double.IsFinite(rules.FrostWarningC) || rules.FrostWarningC is < -80.0 or > 80.0)
        {
            errors.Add("Frost warning must be between -80 and 80 C.");
        }

        if (!double.IsFinite(rules.HighHumidityPercent) || rules.HighHumidityPercent is < 0.0 or > 100.0)
        {
            errors.Add("High humidity threshold must be between 0 and 100 percent.");
        }

        if (!double.IsFinite(rules.PressureDropHPaPerHour) || rules.PressureDropHPaPerHour is < -100.0 or > 0.0)
        {
            errors.Add("Pressure drop threshold must be between -100 and 0 hPa per hour.");
        }

        if (rules.OfflineMultiplier is < 1 or > 100)
        {
            errors.Add("Offline multiplier must be between 1 and 100.");
        }
    }

    private static void ValidateUi(UiOptions ui, List<string> errors)
    {
        if (ui.StatusSnapshotSeconds is < 1 or > 3_600)
        {
            errors.Add("Live status cadence must be between 1 and 3600 seconds.");
        }

        if (ui.ChartSnapshotSeconds is < 1 or > 3_600)
        {
            errors.Add("Live chart cadence must be between 1 and 3600 seconds.");
        }
    }

    private static void ValidateAdapter(AdapterOptions adapter, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(adapter.Name))
        {
            errors.Add("Adapter name must be configured.");
        }

        if (string.IsNullOrWhiteSpace(adapter.Serial))
        {
            errors.Add($"Adapter '{adapter.Name}' has no serial.");
        }

        if (adapter.I2cFrequencyKHz is uint i2cFrequencyKHz && !SupportedI2cRatesKHz.Contains(i2cFrequencyKHz))
        {
            errors.Add($"Adapter '{adapter.Name}' I2C bus mode must be one of 100, 400, 1000, or 3400 kHz.");
        }

        if (adapter.PeriodMs is int periodMs && (periodMs < 250 || periodMs > 600_000))
        {
            errors.Add($"Adapter '{adapter.Name}' period must be between 250 and 600000 ms.");
        }

        if (adapter.Sensors.Length is < 1 or > 2)
        {
            errors.Add($"Adapter '{adapter.Name}' must have one or two BME680 sensors.");
        }

        var addresses = new SmallAddressSet();
        foreach (var sensor in adapter.Sensors)
        {
            ValidateSensor(adapter, sensor, ref addresses, errors);
        }
    }

    private static void ValidateSensor(
        AdapterOptions adapter,
        SensorOptions sensor,
        ref SmallAddressSet addresses,
        List<string> errors
    )
    {
        if (string.IsNullOrWhiteSpace(sensor.StationId))
        {
            errors.Add($"Adapter '{adapter.Name}' has a sensor with no station id.");
        }

        if (!string.Equals(sensor.Kind, "BME680", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses unsupported kind '{sensor.Kind}'.");
        }

        if (sensor.ElevationM is < -500 or > 9000)
        {
            errors.Add($"Sensor '{sensor.StationId}' uses unsupported elevation {sensor.ElevationM:0.##} m.");
        }

        if (!TryParseI2cAddress(sensor.Address, out byte address))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses invalid BME680 address '{sensor.Address}'.");
            return;
        }

        if (address is not (0x76 or 0x77))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses unsupported BME680 address 0x{address:X2}.");
        }

        if (!addresses.Add(address))
        {
            errors.Add($"Adapter '{adapter.Name}' has duplicate sensor address 0x{address:X2}.");
        }
    }

    private struct SmallAddressSet
    {
        private byte _first;
        private byte _second;
        private int _count;
        private HashSet<byte>? _extra;

        public bool Add(byte address)
        {
            if (_count == 0)
            {
                _first = address;
                _count = 1;
                return true;
            }

            if (_count == 1)
            {
                if (address == _first)
                {
                    return false;
                }

                _second = address;
                _count = 2;
                return true;
            }

            _extra ??= [_first, _second];
            if (!_extra.Add(address))
            {
                return false;
            }

            _count++;
            return true;
        }
    }
}
