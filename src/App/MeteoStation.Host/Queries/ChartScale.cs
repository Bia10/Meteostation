using System.Globalization;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

internal readonly record struct ChartScaleSelection(string Mode, double? Minimum, double? Maximum);

internal static class ChartScale
{
    public const string Stable = "stable";
    public const string Auto = "auto";
    public const string Custom = "custom";

    private static readonly StationChartScaleView[] ScaleViewDefinitions = [new(Stable, "Stable"), new(Auto, "Auto")];

    public static IReadOnlyList<StationChartScaleView> ScaleViews { get; } = Array.AsReadOnly(ScaleViewDefinitions);

    public static ChartScaleSelection Normalize(string? scale, string? yMin, string? yMax)
    {
        string mode = NormalizeMode(scale);
        if (mode == Custom && TryParseBounds(yMin, yMax, out double minimum, out double maximum))
        {
            return new ChartScaleSelection(Custom, minimum, maximum);
        }

        return new ChartScaleSelection(mode == Custom ? Stable : mode, null, null);
    }

    public static string GetDisplayName(string mode) =>
        mode switch
        {
            Auto => "auto",
            Custom => "custom",
            _ => "stable",
        };

    internal static string FormatQueryValue(double value) => value.ToString("G17", CultureInfo.InvariantCulture);

    private static string NormalizeMode(string? scale)
    {
        ReadOnlySpan<char> value = scale.AsSpan().Trim();
        if (value.Equals(Auto, StringComparison.OrdinalIgnoreCase))
        {
            return Auto;
        }

        return value.Equals(Custom, StringComparison.OrdinalIgnoreCase) ? Custom : Stable;
    }

    private static bool TryParseBounds(string? yMin, string? yMax, out double minimum, out double maximum)
    {
        if (
            double.TryParse(yMin, NumberStyles.Float, CultureInfo.InvariantCulture, out minimum)
            && double.TryParse(yMax, NumberStyles.Float, CultureInfo.InvariantCulture, out maximum)
            && double.IsFinite(minimum)
            && double.IsFinite(maximum)
            && maximum > minimum
        )
        {
            return true;
        }

        minimum = 0.0;
        maximum = 0.0;
        return false;
    }
}
