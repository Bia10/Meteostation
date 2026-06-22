namespace MeteoStation.Host.UiModels;

public sealed record LiveStationChartsView(
    string StationId,
    string Range,
    string ChartScale,
    string ChartTimeScale,
    double? ChartYMin,
    double? ChartYMax,
    LiveStationChartView[] Charts
);

public readonly record struct LiveStationChartView(string Title, string Tone, string Svg);
