using System.Globalization;

namespace MeteoStation.Host;

internal static class StationDetailLinkBuilder
{
    private static readonly StationRangeOption[] RangeOptionDefinitions =
    [
        new("5m", "5min"),
        new("1h", "1h"),
        new("1d", "1d"),
        new("7d", "7d"),
    ];

    public static IReadOnlyList<StationRangeOption> RangeOptions { get; } = Array.AsReadOnly(RangeOptionDefinitions);

    public static string BuildLiveFramePath(
        string stationId,
        string range,
        string? timeAmount,
        string? timeUnit,
        string metric,
        string scale,
        string timeScale,
        double? yMin,
        double? yMax,
        string tab
    ) =>
        BuildStationDetailPath(
            string.Create(CultureInfo.InvariantCulture, $"/live/stations/{Uri.EscapeDataString(stationId)}/detail"),
            range,
            timeAmount,
            timeUnit,
            metric,
            scale,
            timeScale,
            yMin,
            yMax,
            tab
        );

    public static string BuildTabPath(
        string stationPath,
        string range,
        string? timeAmount,
        string? timeUnit,
        string metric,
        string scale,
        string timeScale,
        double? yMin,
        double? yMax,
        string tab
    ) => BuildStationDetailPath(stationPath, range, timeAmount, timeUnit, metric, scale, timeScale, yMin, yMax, tab);

    public static string BuildChartPath(
        string stationPath,
        string range,
        string? timeAmount,
        string? timeUnit,
        string metric,
        string scale,
        string timeScale,
        double? yMin,
        double? yMax
    ) =>
        BuildStationDetailPath(
            stationPath,
            range,
            timeAmount,
            timeUnit,
            metric,
            scale,
            timeScale,
            yMin,
            yMax,
            "charts"
        );

    public static string BuildScaleBoundsQuery(double? yMin, double? yMax) =>
        yMin is double minimum && yMax is double maximum
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"&yMin={Uri.EscapeDataString(FormatScaleQueryValue(minimum))}&yMax={Uri.EscapeDataString(FormatScaleQueryValue(maximum))}"
            )
            : string.Empty;

    public static string BuildTimeQuery(string? timeAmount, string? timeUnit) =>
        timeAmount is not null && timeUnit is not null
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"&timeAmount={Uri.EscapeDataString(timeAmount)}&timeUnit={Uri.EscapeDataString(timeUnit)}"
            )
            : string.Empty;

    public static string FormatScaleInput(double? value) =>
        value is double concreteValue ? concreteValue.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty;

    private static string BuildStationDetailPath(
        string stationPath,
        string range,
        string? timeAmount,
        string? timeUnit,
        string metric,
        string scale,
        string timeScale,
        double? yMin,
        double? yMax,
        string tab
    ) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{stationPath}?range={Uri.EscapeDataString(range)}{BuildTimeQuery(timeAmount, timeUnit)}&metric={Uri.EscapeDataString(metric)}&scale={Uri.EscapeDataString(scale)}&timeScale={Uri.EscapeDataString(timeScale)}{BuildScaleBoundsQuery(yMin, yMax)}&tab={Uri.EscapeDataString(tab)}"
        );

    private static string FormatScaleQueryValue(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}

internal readonly record struct StationRangeOption(string Value, string Label);
