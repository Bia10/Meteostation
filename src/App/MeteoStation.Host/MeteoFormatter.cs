using System.Globalization;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Host;

public static class MeteoFormatter
{
    public static string Format(double value, bool hasValue, string format) =>
        hasValue ? value.ToString(format, CultureInfo.InvariantCulture) : "n/a";

    public static string CssForQuality(ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "quality-good",
            ReadingQuality.Warmup => "quality-warmup",
            ReadingQuality.Suspicious => "quality-warn",
            ReadingQuality.Failed => "quality-bad",
            _ => "quality-unknown",
        };
}
