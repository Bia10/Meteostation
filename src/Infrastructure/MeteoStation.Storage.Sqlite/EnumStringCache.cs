using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Storage.Sqlite;

internal static class EnumStringCache
{
    public static string ToCachedString(this SensorKind kind) =>
        kind switch
        {
            SensorKind.Bme680 => "Bme680",
            _ => kind.ToString(),
        };

    public static string ToCachedString(this ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "Good",
            ReadingQuality.Warmup => "Warmup",
            ReadingQuality.Suspicious => "Suspicious",
            ReadingQuality.Failed => "Failed",
            ReadingQuality.Partial => "Partial",
            _ => quality.ToString(),
        };

    public static string ToCachedString(this SensorState state) =>
        state switch
        {
            SensorState.Healthy => "Healthy",
            SensorState.Offline => "Offline",
            _ => state.ToString(),
        };

    public static string ToCachedString(this AlertSeverity severity) =>
        severity switch
        {
            AlertSeverity.Info => "Info",
            AlertSeverity.Warning => "Warning",
            AlertSeverity.Critical => "Critical",
            _ => severity.ToString(),
        };

    public static ReadingQuality ParseReadingQuality(string val) =>
        val switch
        {
            "Good" => ReadingQuality.Good,
            "Warmup" => ReadingQuality.Warmup,
            "Suspicious" => ReadingQuality.Suspicious,
            "Failed" => ReadingQuality.Failed,
            "Partial" => ReadingQuality.Partial,
            _ => Enum.Parse<ReadingQuality>(val),
        };

    public static SensorState ParseSensorState(string val) =>
        val switch
        {
            "Healthy" => SensorState.Healthy,
            "Offline" => SensorState.Offline,
            _ => Enum.Parse<SensorState>(val),
        };

    public static AlertSeverity ParseAlertSeverity(string val) =>
        val switch
        {
            "Info" => AlertSeverity.Info,
            "Warning" => AlertSeverity.Warning,
            "Critical" => AlertSeverity.Critical,
            _ => Enum.Parse<AlertSeverity>(val),
        };
}
