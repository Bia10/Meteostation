using System.Globalization;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Host;

public static class MeteoFormatter
{
    public static string Format(double value, bool hasValue, string format) =>
        hasValue ? value.ToString(format, CultureInfo.InvariantCulture) : "n/a";

    public static string Format(double? value, string format) =>
        value?.ToString(format, CultureInfo.InvariantCulture) ?? "n/a";

    public static string CssForQuality(ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "quality-good",
            ReadingQuality.Warmup => "quality-warmup",
            ReadingQuality.Suspicious => "quality-warn",
            ReadingQuality.Failed => "quality-bad",
            _ => "quality-unknown",
        };

    public static string LabelForQuality(ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "Good",
            ReadingQuality.Warmup => "Warmup",
            ReadingQuality.Partial => "Partial",
            ReadingQuality.Suspicious => "Suspicious",
            ReadingQuality.Failed => "Failed",
            _ => "Unknown",
        };

    public static string CssForStationStatus(string? statusClass, ReadingQuality quality) =>
        statusClass switch
        {
            "offline" or "missing" => "quality-bad",
            "stale" or "degraded" => "quality-warn",
            "warmup" => "quality-warmup",
            "reporting" => CssForQuality(quality),
            _ => CssForQuality(quality),
        };

    public static string FormatI2cAddress(byte address) =>
        address switch
        {
            0x76 => "Primary (0x76)",
            0x77 => "Secondary (0x77)",
            _ => string.Create(CultureInfo.InvariantCulture, $"I2C 0x{address:X2}"),
        };

    public static string Bme680StateLabel(string? statusClass, bool isWarmup) =>
        Bme680StateClass(statusClass, isWarmup) switch
        {
            "warmup" => "GasWarmingUp",
            "missing" => "Not connected",
            _ => "Operating",
        };

    public static string Bme680StateClass(string? statusClass, bool isWarmup)
    {
        if (statusClass is "offline" or "missing" or "stale")
        {
            return "missing";
        }

        return statusClass == "warmup" || isWarmup ? "warmup" : "reporting";
    }
}
