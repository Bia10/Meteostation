namespace MeteoStation.Host.UiModels;

public sealed record StationDetailShellView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string StationId,
    string Range,
    string ChartMetric,
    string ActiveTab
);

public sealed record StationDetailView(
    DateTimeOffset GeneratedAtUtc,
    string StationId,
    string Range,
    string ChartMetric,
    StationChartMetricView[] ChartMetrics,
    string ActiveTab,
    StationLatestView Latest,
    StationLatestView[] Readings,
    StationContextMetricsView ContextMetrics,
    StationAirQualityAssessmentView AirQualityAssessment,
    StationMetricSummaryView[] MetricSummaries,
    StationSignalAnalysisView[] SignalAnalyses,
    StationMetricRelationshipView[] MetricRelationships,
    StationDetectedEventView[] DetectedEvents
);

public readonly record struct StationChartMetricView(string Metric, string Label);
