using MeteoStation.Meterology;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationSignalAnalysisView(string Label, TimeSeriesSignalAnalysis Analysis);
