using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

internal readonly record struct ChartTimeScaleSelection(string Mode);

internal static class ChartTimeScale
{
    public const string Stable = "stable";
    public const string Auto = "auto";

    private static readonly StationChartTimeScaleView[] TimeScaleViewDefinitions =
    [
        new(Stable, "Full Range"),
        new(Auto, "Fit Data"),
    ];

    public static IReadOnlyList<StationChartTimeScaleView> TimeScaleViews { get; } =
        Array.AsReadOnly(TimeScaleViewDefinitions);

    public static ChartTimeScaleSelection Normalize(string? timeScale) => new(NormalizeMode(timeScale));

    public static string GetDisplayName(string mode) =>
        mode switch
        {
            Auto => "fit to data",
            _ => "full range",
        };

    private static string NormalizeMode(string? timeScale) =>
        timeScale.AsSpan().Trim().Equals(Auto, StringComparison.OrdinalIgnoreCase) ? Auto : Stable;
}
