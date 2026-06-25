namespace MeteoStation.Host.UiModels;

public sealed record LiveStationChartsView(
    string StationId,
    string Range,
    string RangeQuery,
    string? TimeAmount,
    string? TimeUnit,
    string ChartMetric,
    string ChartScale,
    string ChartTimeScale,
    double? ChartYMin,
    double? ChartYMax,
    LiveStationChartView Chart
);

public readonly record struct LiveStationChartView(string Title, string Tone, string Svg);
