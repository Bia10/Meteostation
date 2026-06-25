using System.Globalization;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Configuration;

public static class OptionsValidation
{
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

        ReadOnlySpan<char> span = value.AsSpan().Trim();
        if (span.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return byte.TryParse(span[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
        }

        return byte.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out address);
    }

    public static string[] Validate(MeteoStationOptions options)
    {
        List<string> errors = [];

        if (options.Adapters.Length == 0 && !options.Acquisition.AutoDiscoverHardware)
        {
            errors.Add("At least one adapter must be configured when hardware auto-discovery is disabled.");
        }

        ValidateStorage(options.Storage, errors);
        ValidateAcquisition(options.Acquisition, errors);
        ValidateRules(options.Rules, errors);
        ValidateUi(options.Ui, errors);

        foreach (var adapter in options.Adapters)
        {
            ValidateAdapter(adapter, options.Acquisition.AutoDiscoverHardware, errors);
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

        if (!IsWithin(storage.RetentionDays, MeteoStationOptionLimits.StorageRetentionDays))
        {
            errors.Add(FormatRangeError("Storage retention days", MeteoStationOptionLimits.StorageRetentionDays));
        }
    }

    private static void ValidateAcquisition(AcquisitionOptions acquisition, List<string> errors)
    {
        if (!IsWithin(acquisition.DefaultPeriodMs, MeteoStationOptionLimits.AcquisitionPeriodMs))
        {
            errors.Add(
                FormatRangeError("Default acquisition period", MeteoStationOptionLimits.AcquisitionPeriodMs, " ms")
            );
        }

        if (!I2cBusModes.IsSupported(acquisition.DefaultI2cFrequencyKHz))
        {
            errors.Add($"Default I2C bus mode must be {I2cBusModes.SupportedDisplayList}.");
        }

        if (!IsWithin(acquisition.WarmupSeconds, MeteoStationOptionLimits.WarmupSeconds))
        {
            errors.Add(FormatRangeError("Warmup seconds", MeteoStationOptionLimits.WarmupSeconds));
        }

        if (!IsWithin(acquisition.MaxConcurrentAdapters, MeteoStationOptionLimits.MaxConcurrentAdapters))
        {
            errors.Add(FormatRangeError("Max concurrent adapters", MeteoStationOptionLimits.MaxConcurrentAdapters));
        }

        if (!IsWithin(acquisition.AdapterRetrySeconds, MeteoStationOptionLimits.AdapterRetrySeconds))
        {
            errors.Add(FormatRangeError("Adapter retry seconds", MeteoStationOptionLimits.AdapterRetrySeconds));
        }
    }

    private static void ValidateRules(RuleOptions rules, List<string> errors)
    {
        if (!IsWithin(rules.FrostWarningC, MeteoStationOptionLimits.FrostWarningC))
        {
            errors.Add(FormatRangeError("Frost warning", MeteoStationOptionLimits.FrostWarningC, " C"));
        }

        if (!IsWithin(rules.HighHumidityPercent, MeteoStationOptionLimits.HighHumidityPercent))
        {
            errors.Add(
                FormatRangeError("High humidity threshold", MeteoStationOptionLimits.HighHumidityPercent, " percent")
            );
        }

        if (!IsWithin(rules.PressureDropHPaPerHour, MeteoStationOptionLimits.PressureDropHPaPerHour))
        {
            errors.Add(
                FormatRangeError(
                    "Pressure drop threshold",
                    MeteoStationOptionLimits.PressureDropHPaPerHour,
                    " hPa per hour"
                )
            );
        }

        if (!IsWithin(rules.OfflineMultiplier, MeteoStationOptionLimits.OfflineMultiplier))
        {
            errors.Add(FormatRangeError("Offline multiplier", MeteoStationOptionLimits.OfflineMultiplier));
        }
    }

    private static void ValidateUi(UiOptions ui, List<string> errors)
    {
        if (!IsWithin(ui.StatusSnapshotSeconds, MeteoStationOptionLimits.LiveUiCadenceSeconds))
        {
            errors.Add(
                FormatRangeError("Live status cadence", MeteoStationOptionLimits.LiveUiCadenceSeconds, " seconds")
            );
        }

        if (!IsWithin(ui.ChartSnapshotSeconds, MeteoStationOptionLimits.LiveUiCadenceSeconds))
        {
            errors.Add(
                FormatRangeError("Live chart cadence", MeteoStationOptionLimits.LiveUiCadenceSeconds, " seconds")
            );
        }
    }

    private static void ValidateAdapter(AdapterOptions adapter, bool autoDiscoverHardware, List<string> errors)
    {
        if (!autoDiscoverHardware && string.IsNullOrWhiteSpace(adapter.Name))
        {
            errors.Add("Adapter name must be configured.");
        }

        string adapterLabel = GetAdapterLabel(adapter);

        if (string.IsNullOrWhiteSpace(adapter.Serial))
        {
            errors.Add($"Adapter '{adapterLabel}' has no serial.");
        }

        if (adapter.I2cFrequencyKHz is uint i2cFrequencyKHz && !I2cBusModes.IsSupported(i2cFrequencyKHz))
        {
            errors.Add($"Adapter '{adapterLabel}' I2C bus mode must be {I2cBusModes.SupportedDisplayList}.");
        }

        if (adapter.PeriodMs is int periodMs && !IsWithin(periodMs, MeteoStationOptionLimits.AcquisitionPeriodMs))
        {
            errors.Add(
                FormatRangeError(
                    $"Adapter '{adapterLabel}' period",
                    MeteoStationOptionLimits.AcquisitionPeriodMs,
                    " ms"
                )
            );
        }

        if (
            (
                !autoDiscoverHardware
                && adapter.Sensors.Length < MeteoStationOptionLimits.ConfiguredBme680SensorsPerAdapter.Min
            )
            || adapter.Sensors.Length > MeteoStationOptionLimits.ConfiguredBme680SensorsPerAdapter.Max
        )
        {
            errors.Add($"Adapter '{adapterLabel}' must have one or two BME680 sensors.");
        }

        var addresses = new Bme680AddressSet();
        foreach (var sensor in adapter.Sensors)
        {
            ValidateSensor(adapter, sensor, autoDiscoverHardware, ref addresses, errors);
        }
    }

    private static void ValidateSensor(
        AdapterOptions adapter,
        SensorOptions sensor,
        bool autoDiscoverHardware,
        ref Bme680AddressSet addresses,
        List<string> errors
    )
    {
        string adapterLabel = GetAdapterLabel(adapter);
        if (!autoDiscoverHardware && string.IsNullOrWhiteSpace(sensor.StationId))
        {
            errors.Add($"Adapter '{adapterLabel}' has a sensor with no station id.");
        }

        if (!string.Equals(sensor.Kind, Bme680Hardware.CanonicalKind, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses unsupported kind '{sensor.Kind}'.");
        }

        if (sensor.ElevationM is double elevation && !IsWithin(elevation, MeteoStationOptionLimits.SensorElevationM))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses unsupported elevation {sensor.ElevationM:0.##} m.");
        }

        if (!TryParseI2cAddress(sensor.Address, out byte address))
        {
            errors.Add($"Sensor '{sensor.StationId}' uses invalid BME680 address '{sensor.Address}'.");
            return;
        }

        if (!Bme680Hardware.IsKnownAddress(address))
        {
            errors.Add(
                $"Sensor '{sensor.StationId}' uses unsupported BME680 address {Bme680Hardware.FormatHexAddress(address)}."
            );
        }

        if (!addresses.Add(address))
        {
            errors.Add(
                $"Adapter '{adapterLabel}' has duplicate sensor address {Bme680Hardware.FormatHexAddress(address)}."
            );
        }
    }

    private static string GetAdapterLabel(AdapterOptions adapter)
    {
        if (!string.IsNullOrWhiteSpace(adapter.Name))
        {
            return adapter.Name;
        }

        if (!string.IsNullOrWhiteSpace(adapter.Serial))
        {
            return adapter.Serial;
        }

        return "unnamed-adapter";
    }

    private static bool IsWithin(int value, IntOptionLimit limit) => value >= limit.Min && value <= limit.Max;

    private static bool IsWithin(double value, DoubleOptionLimit limit) =>
        double.IsFinite(value) && value >= limit.Min && value <= limit.Max;

    private static string FormatRangeError(string label, IntOptionLimit limit, string unit = "") =>
        string.Create(CultureInfo.InvariantCulture, $"{label} must be between {limit.Min} and {limit.Max}{unit}.");

    private static string FormatRangeError(string label, DoubleOptionLimit limit, string unit = "") =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{label} must be between {limit.Min:0.###} and {limit.Max:0.###}{unit}."
        );

    private struct Bme680AddressSet
    {
        private bool _hasPrimary;
        private bool _hasSecondary;

        public bool Add(byte address)
        {
            if (address == Bme680Hardware.PrimaryI2cAddress)
            {
                return AddKnownAddress(ref _hasPrimary);
            }

            if (address == Bme680Hardware.SecondaryI2cAddress)
            {
                return AddKnownAddress(ref _hasSecondary);
            }

            return true;
        }

        private static bool AddKnownAddress(ref bool hasAddress)
        {
            if (hasAddress)
            {
                return false;
            }

            hasAddress = true;
            return true;
        }
    }
}
