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
    LiveStationChartView Chart,
    bool RenderScaleControls = true
)
{
    public LiveStationChartScaleControlsView ScaleControls =>
        new(StationId, RangeQuery, TimeAmount, TimeUnit, ChartMetric, ChartScale, ChartTimeScale, ChartYMin, ChartYMax);
}

public readonly record struct LiveStationChartView(string Title, string Tone, string Svg);

public sealed record LiveStationChartScaleControlsView(
    string StationId,
    string RangeQuery,
    string? TimeAmount,
    string? TimeUnit,
    string ChartMetric,
    string ChartScale,
    string ChartTimeScale,
    double? ChartYMin,
    double? ChartYMax,
    bool IsPinned = false
);
