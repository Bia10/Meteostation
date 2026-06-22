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
            _ => ThrowUnsupportedSensorKind(kind),
        };

    public static string ToCachedString(this ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "Good",
            ReadingQuality.Warmup => "Warmup",
            ReadingQuality.Suspicious => "Suspicious",
            ReadingQuality.Failed => "Failed",
            ReadingQuality.Partial => "Partial",
            _ => ThrowUnsupportedReadingQuality(quality),
        };

    public static string ToCachedString(this SensorState state) =>
        state switch
        {
            SensorState.Unknown => "Unknown",
            SensorState.Healthy => "Healthy",
            SensorState.Warmup => "Warmup",
            SensorState.Degraded => "Degraded",
            SensorState.Offline => "Offline",
            SensorState.Missing => "Missing",
            _ => ThrowUnsupportedSensorState(state),
        };

    public static string ToCachedString(this AlertSeverity severity) =>
        severity switch
        {
            AlertSeverity.Info => "Info",
            AlertSeverity.Warning => "Warning",
            AlertSeverity.Critical => "Critical",
            _ => ThrowUnsupportedAlertSeverity(severity),
        };

    public static ReadingQuality ParseReadingQuality(string val) =>
        val switch
        {
            "Good" => ReadingQuality.Good,
            "Warmup" => ReadingQuality.Warmup,
            "Suspicious" => ReadingQuality.Suspicious,
            "Failed" => ReadingQuality.Failed,
            "Partial" => ReadingQuality.Partial,
            _ => ThrowUnsupportedReadingQuality(val),
        };

    public static SensorState ParseSensorState(string val) =>
        val switch
        {
            "Unknown" => SensorState.Unknown,
            "Healthy" => SensorState.Healthy,
            "Warmup" => SensorState.Warmup,
            "Degraded" => SensorState.Degraded,
            "Offline" => SensorState.Offline,
            "Missing" => SensorState.Missing,
            _ => ThrowUnsupportedSensorState(val),
        };

    public static AlertSeverity ParseAlertSeverity(string val) =>
        val switch
        {
            "Info" => AlertSeverity.Info,
            "Warning" => AlertSeverity.Warning,
            "Critical" => AlertSeverity.Critical,
            _ => ThrowUnsupportedAlertSeverity(val),
        };

    private static string ThrowUnsupportedSensorKind(SensorKind kind) =>
        throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported sensor kind.");

    private static string ThrowUnsupportedReadingQuality(ReadingQuality quality) =>
        throw new ArgumentOutOfRangeException(nameof(quality), quality, "Unsupported reading quality.");

    private static string ThrowUnsupportedSensorState(SensorState state) =>
        throw new ArgumentOutOfRangeException(nameof(state), state, "Unsupported sensor state.");

    private static string ThrowUnsupportedAlertSeverity(AlertSeverity severity) =>
        throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unsupported alert severity.");

    private static ReadingQuality ThrowUnsupportedReadingQuality(string value) =>
        throw new FormatException($"Unsupported reading quality '{value}'.");

    private static SensorState ThrowUnsupportedSensorState(string value) =>
        throw new FormatException($"Unsupported sensor state '{value}'.");

    private static AlertSeverity ThrowUnsupportedAlertSeverity(string value) =>
        throw new FormatException($"Unsupported alert severity '{value}'.");
}
