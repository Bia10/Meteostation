using MeteoStation.Meterology;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationMetricRelationshipView(
    string LeftLabel,
    string RightLabel,
    TimeSeriesCorrelation Correlation
);
