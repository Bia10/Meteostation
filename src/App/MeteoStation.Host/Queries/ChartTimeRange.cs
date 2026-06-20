using System.Globalization;

namespace MeteoStation.Host.Queries;

internal readonly record struct ChartTimeRangeSelection(
    TimeSpan Span,
    string Label,
    string Range,
    string? TimeAmount,
    string? TimeUnit
);

internal static class ChartTimeRange
{
    public const string Custom = "custom";

    private const double MinimumMinutes = 1.0;
    private const double MaximumMinutes = 10_080.0;

    public static ChartTimeRangeSelection Normalize(string? range, string? timeAmount, string? timeUnit)
    {
        if (
            string.Equals(range?.Trim(), Custom, StringComparison.OrdinalIgnoreCase)
            && TryParseCustom(timeAmount, timeUnit, out var custom)
        )
        {
            return custom;
        }

        var preset = ReadingRange.Normalize(range);
        return new ChartTimeRangeSelection(preset.Span, preset.Label, preset.Label, null, null);
    }

    public static int GetChartQueryLimit(ChartTimeRangeSelection selection) =>
        selection.Span <= TimeSpan.FromHours(1) ? 3_600
        : selection.Span <= TimeSpan.FromHours(24) ? 7_200
        : 12_000;

    internal static string FormatQueryAmount(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static bool TryParseCustom(string? timeAmount, string? timeUnit, out ChartTimeRangeSelection selection)
    {
        selection = default;
        if (
            !double.TryParse(timeAmount, NumberStyles.Float, CultureInfo.InvariantCulture, out double amount)
            || !double.IsFinite(amount)
            || amount <= 0.0
            || NormalizeUnit(timeUnit) is not string unit
        )
        {
            return false;
        }

        double minutes = unit switch
        {
            "m" => amount,
            "h" => amount * 60.0,
            _ => amount * 1_440.0,
        };
        minutes = Math.Clamp(minutes, MinimumMinutes, MaximumMinutes);
        double canonicalAmount = unit switch
        {
            "m" => minutes,
            "h" => minutes / 60.0,
            _ => minutes / 1_440.0,
        };
        string formattedAmount = FormatQueryAmount(canonicalAmount);
        string label = FormatDisplayLabel(unit, canonicalAmount, minutes);
        selection = new ChartTimeRangeSelection(TimeSpan.FromMinutes(minutes), label, Custom, formattedAmount, unit);
        return true;
    }

    private static string? NormalizeUnit(string? unit) =>
        unit?.Trim().ToLowerInvariant() switch
        {
            "m" or "min" or "minute" or "minutes" => "m",
            "h" or "hr" or "hour" or "hours" => "h",
            "d" or "day" or "days" => "d",
            _ => null,
        };

    private static string FormatDisplayLabel(string unit, double canonicalAmount, double minutes) =>
        unit switch
        {
            "d" when canonicalAmount < 1.0 => minutes < 60.0
                ? $"{FormatQueryAmount(minutes)}m"
                : $"{FormatQueryAmount(minutes / 60.0)}h",
            "h" when canonicalAmount < 1.0 => $"{FormatQueryAmount(minutes)}m",
            _ => $"{FormatQueryAmount(canonicalAmount)}{unit}",
        };
}
