using MeteoStation.Meterology;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationMetricSummaryView(string Label, string Unit, TimeSeriesStatistics Statistics);
