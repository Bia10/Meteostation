using System.Globalization;

namespace MeteoStation.Configuration;

public static class OptionsValidation
{
    public static byte ParseI2cAddress(string value)
    {
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return byte.Parse(value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return byte.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    public static string[] Validate(MeteoStationOptions options)
    {
        List<string> errors = [];

        if (options.Adapters.Length == 0)
        {
            errors.Add("At least one adapter must be configured.");
        }

        foreach (var adapter in options.Adapters)
        {
            if (string.IsNullOrWhiteSpace(adapter.Serial))
            {
                errors.Add($"Adapter '{adapter.Name}' has no serial.");
            }

            if (adapter.Sensors.Length is < 1 or > 2)
            {
                errors.Add($"Adapter '{adapter.Name}' must have one or two BME680 sensors.");
            }

            HashSet<byte> addresses = [];
            foreach (var sensor in adapter.Sensors)
            {
                byte address = ParseI2cAddress(sensor.Address);
                if (address is not (0x76 or 0x77))
                {
                    errors.Add($"Sensor '{sensor.StationId}' uses unsupported BME680 address 0x{address:X2}.");
                }

                if (!addresses.Add(address))
                {
                    errors.Add($"Adapter '{adapter.Name}' has duplicate sensor address 0x{address:X2}.");
                }
            }
        }

        return [.. errors];
    }
}
