using System.Globalization;
using System.Text;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Host;

public static class MeteoFormatter
{
    private const string DateTimeFormat = "yyyy-MM-dd HH:mm:ss";
    private const int DateTimeTextLength = 19;
    private const int TimeTextLength = 8;

    public static string Format(double value, bool hasValue, string format) =>
        hasValue ? value.ToString(format, CultureInfo.InvariantCulture) : "n/a";

    public static string Format(double? value, string format) =>
        value?.ToString(format, CultureInfo.InvariantCulture) ?? "n/a";

    public static string FormatAdapterDisplayName(string? adapterName, string serial)
    {
        string normalizedSerial = NormalizeDisplayLabel(serial.Trim());
        string normalizedName = NormalizeDisplayLabel(adapterName ?? string.Empty);

        if (
            normalizedName.Length > normalizedSerial.Length
            && normalizedName.Contains(normalizedSerial, StringComparison.OrdinalIgnoreCase)
        )
        {
            return normalizedName;
        }

        return normalizedSerial.Length == 0 ? normalizedName : $"FT232H {normalizedSerial}";
    }

    public static string FormatSensorDisplayName(string? location, string stationId)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            return NormalizeDisplayLabel(location.Trim());
        }

        return TryFormatAutoDiscoverySensorDisplayName(stationId, out string displayName)
            ? displayName
            : NormalizeDisplayLabel(stationId.Trim());
    }

    public static string FormatStationDisplayName(
        string? adapterName,
        string adapterSerial,
        string? location,
        string stationId
    )
    {
        string adapterDisplayName = FormatAdapterDisplayName(adapterName, adapterSerial);
        string sensorDisplayName = FormatSensorDisplayName(location, stationId);
        return $"{adapterDisplayName} / {sensorDisplayName}";
    }

    public static string FormatHostDateTime(DateTimeOffset value) => FormatHostDateTime(value, TimeZoneInfo.Local);

    public static string FormatHostDateTime(DateTimeOffset value, TimeZoneInfo displayTimeZone) =>
        FormatHostTimestamp(TimeZoneInfo.ConvertTime(value, displayTimeZone), DateTimeFormat, DateTimeTextLength);

    public static string FormatHostDateTime(DateTimeOffset? value, string fallback) =>
        value is DateTimeOffset concreteValue ? FormatHostDateTime(concreteValue) : fallback;

    public static string FormatHostTime(DateTimeOffset value) => FormatHostTime(value, TimeZoneInfo.Local);

    public static string FormatHostTime(DateTimeOffset value, TimeZoneInfo displayTimeZone) =>
        FormatHostTimestamp(TimeZoneInfo.ConvertTime(value, displayTimeZone), "HH:mm:ss", TimeTextLength);

    public static string FormatHostTime(DateTimeOffset? value, string fallback) =>
        value is DateTimeOffset concreteValue ? FormatHostTime(concreteValue) : fallback;

    public static string FormatRelativeAge(DateTimeOffset generatedAtUtc, DateTimeOffset observedAtUtc)
    {
        TimeSpan age = generatedAtUtc - observedAtUtc;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        return age.TotalMinutes < 1 ? "Just now"
            : age.TotalHours < 1 ? $"{Math.Max(1, (int)age.TotalMinutes).ToString(CultureInfo.InvariantCulture)}m ago"
            : $"{age.TotalHours.ToString("0.0", CultureInfo.InvariantCulture)}h ago";
    }

    public static string CssForQuality(ReadingQuality quality) =>
        quality switch
        {
            ReadingQuality.Good => "quality-good",
            ReadingQuality.Warmup => "quality-warmup",
            ReadingQuality.Partial => "quality-partial",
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

    public static string CssForAlertSeverity(AlertSeverity severity) =>
        severity switch
        {
            AlertSeverity.Info => "info",
            AlertSeverity.Warning => "warning",
            AlertSeverity.Critical => "critical",
            _ => "info",
        };

    public static string LabelForAlertSeverity(AlertSeverity severity) =>
        severity switch
        {
            AlertSeverity.Info => "Info",
            AlertSeverity.Warning => "Warning",
            AlertSeverity.Critical => "Critical",
            _ => "Info",
        };

    public static string CssForSensorState(SensorState state) =>
        state switch
        {
            SensorState.Healthy => "healthy",
            SensorState.Warmup => "warmup",
            SensorState.Degraded => "degraded",
            SensorState.Offline => "offline",
            SensorState.Missing => "missing",
            SensorState.Unknown => "unknown",
            _ => "unknown",
        };

    public static string LabelForSensorState(SensorState state) =>
        state switch
        {
            SensorState.Healthy => "Healthy",
            SensorState.Warmup => "Warmup",
            SensorState.Degraded => "Degraded",
            SensorState.Offline => "Offline",
            SensorState.Missing => "Missing",
            SensorState.Unknown => "Unknown",
            _ => "Unknown",
        };

    public static string CssForStationStatus(string? statusClass, ReadingQuality quality) =>
        statusClass switch
        {
            "offline" or "missing" => "quality-bad",
            "stale" or "degraded" => "quality-warn",
            "warmup" => "quality-warmup",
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
            "warmup" => "Warming up",
            "missing" => "Not connected",
            _ => "Operating",
        };

    public static string Bme680StateClass(string? statusClass, bool isWarmup) =>
        statusClass switch
        {
            "offline" or "missing" or "stale" => "missing",
            "warmup" => "warmup",
            _ when isWarmup => "warmup",
            _ => "reporting",
        };

    public static string FormatUtcOffset(TimeSpan offset) =>
        string.Create(GetUtcOffsetTextLength(offset), offset, static (span, value) => WriteUtcOffset(span, value));

    private static string NormalizeDisplayLabel(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var collapsed = new StringBuilder(value.Length);
        bool previousWasSeparator = true;
        foreach (char ch in value)
        {
            if (char.IsWhiteSpace(ch) || ch is '-' or '_')
            {
                if (!previousWasSeparator)
                {
                    collapsed.Append(' ');
                    previousWasSeparator = true;
                }

                continue;
            }

            collapsed.Append(ch);
            previousWasSeparator = false;
        }

        string compact = collapsed.ToString().Trim();
        if (compact.Length == 0)
        {
            return string.Empty;
        }

        string[] tokens = compact.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
        {
            tokens[tokenIndex] = NormalizeDisplayToken(tokens[tokenIndex]);
        }

        return string.Join(' ', tokens);
    }

    private static bool TryFormatAutoDiscoverySensorDisplayName(string stationId, out string displayName)
    {
        displayName = string.Empty;
        string[] segments = stationId.Split(
            '-',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        if (segments.Length < 3 || !segments[0].Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string sensorKind = NormalizeDisplayLabel(segments[1]);
        if (!byte.TryParse(segments[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte address))
        {
            return false;
        }

        displayName = address switch
        {
            0x76 => $"{sensorKind} Primary",
            0x77 => $"{sensorKind} Secondary",
            _ => string.Create(CultureInfo.InvariantCulture, $"{sensorKind} 0x{address:X2}"),
        };
        return true;
    }

    private static string NormalizeDisplayToken(string token)
    {
        if (token.Length == 0)
        {
            return token;
        }

        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return $"0x{token[2..].ToUpperInvariant()}";
        }

        bool hasLetter = false;
        bool hasDigit = false;
        bool allLettersUpper = true;
        bool allLettersLower = true;
        foreach (char ch in token)
        {
            if (char.IsLetter(ch))
            {
                hasLetter = true;
                allLettersUpper &= char.IsUpper(ch);
                allLettersLower &= char.IsLower(ch);
                continue;
            }

            if (char.IsDigit(ch))
            {
                hasDigit = true;
            }
        }

        if (!hasLetter || allLettersUpper)
        {
            return token;
        }

        if (hasDigit && allLettersLower)
        {
            return token.ToUpperInvariant();
        }

        if (!allLettersLower)
        {
            return token;
        }

        return string.Create(
            token.Length,
            token,
            static (span, value) =>
            {
                span[0] = char.ToUpperInvariant(value[0]);
                value.AsSpan(1).CopyTo(span[1..]);
            }
        );
    }

    private static string FormatHostTimestamp(DateTimeOffset hostTime, string format, int timestampLength) =>
        string.Create(
            timestampLength + 1 + GetUtcOffsetTextLength(hostTime.Offset),
            (hostTime, format, timestampLength),
            static (span, state) =>
            {
                if (
                    !state.hostTime.TryFormat(
                        span[..state.timestampLength],
                        out _,
                        state.format,
                        CultureInfo.InvariantCulture
                    )
                )
                {
                    throw new InvalidOperationException("Failed to format host timestamp.");
                }

                span[state.timestampLength] = ' ';
                WriteUtcOffset(span[(state.timestampLength + 1)..], state.hostTime.Offset);
            }
        );

    private static int GetUtcOffsetTextLength(TimeSpan offset) => offset == TimeSpan.Zero ? 3 : 9;

    private static void WriteUtcOffset(Span<char> destination, TimeSpan offset)
    {
        if (offset == TimeSpan.Zero)
        {
            "UTC".AsSpan().CopyTo(destination);
            return;
        }

        TimeSpan absoluteOffset = offset.Duration();
        int totalHours = (int)absoluteOffset.TotalHours;

        destination[0] = 'U';
        destination[1] = 'T';
        destination[2] = 'C';
        destination[3] = offset < TimeSpan.Zero ? '-' : '+';
        destination[4] = (char)('0' + (totalHours / 10));
        destination[5] = (char)('0' + (totalHours % 10));
        destination[6] = ':';
        destination[7] = (char)('0' + (absoluteOffset.Minutes / 10));
        destination[8] = (char)('0' + (absoluteOffset.Minutes % 10));
    }
}
