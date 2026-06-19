namespace MeteoStation.Host.UiModels;

public sealed record LiveStationChartsView(string StationId, string Range, LiveStationChartView[] Charts);

public readonly record struct LiveStationChartView(string Title, string Tone, string Href, string Svg);
