namespace MeteoStation.Host.UiModels;

public sealed record StationDetailShellView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string StationId,
    string Range,
    string RangeQuery,
    string? TimeAmount,
    string? TimeUnit,
    string ChartMetric,
    string ChartScale,
    double? ChartYMin,
    double? ChartYMax,
    string ActiveTab
);

public sealed record StationDetailView(
    DateTimeOffset GeneratedAtUtc,
    string StationId,
    string Range,
    string RangeQuery,
    string? TimeAmount,
    string? TimeUnit,
    string ChartMetric,
    string ChartScale,
    double? ChartYMin,
    double? ChartYMax,
    StationChartMetricView[] ChartMetrics,
    StationChartScaleView[] ChartScales,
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

public readonly record struct StationChartScaleView(string Scale, string Label);
