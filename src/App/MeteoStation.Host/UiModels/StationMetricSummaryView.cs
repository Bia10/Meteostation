using MeteoStation.Meteorology;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationMetricSummaryView(string Label, string Unit, TimeSeriesStatistics Statistics);
