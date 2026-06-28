using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;
using MeteoStation.Meteorology;

namespace MeteoStation.Host.Queries;

public static class StationDetailQuery
{
    private const int PreviewReadingCount = 6;
    private const int MaxContextRows = 2_000;
    private const int MaxAnalysisRows = 2_000;
    private const int MaxSignalAnalysisRows = 384;
    private const int MaxRelationshipRows = 1_000;

    public static async ValueTask<StationDetailView?> LoadAsync(
        string stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? chartMetric,
        string? scale,
        string? timeScale,
        string? yMin,
        string? yMax,
        string? tab,
        IReadingStore readings,
        CancellationToken cancellationToken
    )
    {
        string normalizedChartMetric = NormalizeChartMetric(chartMetric);
        ChartScaleSelection chartScale = ChartScale.Normalize(scale, yMin, yMax);
        ChartTimeScaleSelection chartTimeScale = ChartTimeScale.Normalize(timeScale);
        ChartTimeRangeSelection timeRange = ChartTimeRange.Normalize(range, timeAmount, timeUnit);
        string normalizedTab = NormalizeTab(tab);

        DateTimeOffset generatedAtUtc = DateTimeOffset.UtcNow;
        DateTimeOffset fromUtc = generatedAtUtc - timeRange.Span;
        var latestReading = await readings.GetLatestAsync(stationId, cancellationToken);
        if (latestReading is null)
        {
            return null;
        }

        ProcessedWeatherReading latestReadingValue = latestReading.Value;
        bool requiresRangeRows = StationDetailTabs.RequiresRangeRows(normalizedTab);
        ProcessedWeatherReading[] rows = [];
        if (requiresRangeRows)
        {
            rows = await readings.QueryAsync(
                stationId,
                fromUtc,
                generatedAtUtc,
                GetRangeQueryLimit(timeRange, normalizedTab),
                cancellationToken
            );

            if (rows.Length == 0)
            {
                rows = [latestReadingValue];
            }
        }

        ProcessedWeatherReading latestReadingInRange = requiresRangeRows
            ? rows[FindLatestIndex(rows)]
            : latestReadingValue;
        StationLatestView[] readingViews = requiresRangeRows
            ? CreatePreviewReadingViews(rows)
            : [ViewMapping.ToView(in latestReadingValue)];
        ProcessedWeatherReading[]? analysisRows = null;
        var contextMetrics = BuildContextMetrics(in latestReadingValue);
        if (normalizedTab == StationDetailTabs.Atmosphere)
        {
            analysisRows = SampleRows(rows, MaxAnalysisRows);
            contextMetrics = BuildContextMetrics(analysisRows, FindLatestIndex(analysisRows));
        }

        var airQualityAssessment = new StationAirQualityAssessmentView(default);
        if (normalizedTab == StationDetailTabs.Air)
        {
            analysisRows ??= SampleRows(rows, MaxAnalysisRows);
            airQualityAssessment = StationDetailAnalytics.BuildAirQualityAssessment(analysisRows);
        }

        StationMetricSummaryView[] metricSummaries = [];
        StationSignalAnalysisView[] signalAnalyses = [];
        StationMetricRelationshipView[] metricRelationships = [];
        StationDetectedEventView[] detectedEvents = [];
        if (normalizedTab == StationDetailTabs.Analytics)
        {
            analysisRows ??= SampleRows(rows, MaxAnalysisRows);
            StationAnalyticsReading[] projectedRows = StationDetailAnalytics.ProjectReadings(analysisRows);
            metricSummaries = StationDetailAnalytics.BuildMetricSummaries(projectedRows);
            signalAnalyses = StationDetailAnalytics.BuildSignalAnalyses(
                SampleRows(projectedRows, MaxSignalAnalysisRows)
            );
            metricRelationships = StationDetailAnalytics.BuildMetricRelationships(
                SampleRows(projectedRows, MaxRelationshipRows)
            );
            detectedEvents = StationDetailAnalytics.BuildDetectedEvents(projectedRows);
        }

        return new StationDetailView(
            generatedAtUtc,
            stationId,
            timeRange.Label,
            timeRange.Range,
            timeRange.TimeAmount,
            timeRange.TimeUnit,
            normalizedChartMetric,
            chartScale.Mode,
            chartTimeScale.Mode,
            chartScale.Minimum,
            chartScale.Maximum,
            StationChartCatalog.MetricViews,
            ChartScale.ScaleViews,
            ChartTimeScale.TimeScaleViews,
            normalizedTab,
            ViewMapping.ToView(in latestReadingInRange),
            readingViews,
            contextMetrics,
            airQualityAssessment,
            metricSummaries,
            signalAnalyses,
            metricRelationships,
            detectedEvents
        );
    }

    public static async ValueTask<StationDetailShellView?> LoadShellAsync(
        string stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? chartMetric,
        string? scale,
        string? timeScale,
        string? yMin,
        string? yMax,
        string? tab,
        IReadingStore readings,
        CancellationToken cancellationToken
    )
    {
        var latestReading = await readings.GetLatestAsync(stationId, cancellationToken);
        if (latestReading is null)
        {
            return null;
        }

        string displayName = MeteoFormatter.FormatStationDisplayName(
            latestReading.Value.Endpoint.AdapterName,
            latestReading.Value.Endpoint.AdapterSerial,
            latestReading.Value.Endpoint.Location,
            latestReading.Value.Endpoint.StationId
        );
        ChartScaleSelection chartScale = ChartScale.Normalize(scale, yMin, yMax);
        ChartTimeScaleSelection chartTimeScale = ChartTimeScale.Normalize(timeScale);
        ChartTimeRangeSelection timeRange = ChartTimeRange.Normalize(range, timeAmount, timeUnit);
        return new StationDetailShellView(
            DateTimeOffset.UtcNow,
            true,
            stationId,
            displayName,
            timeRange.Label,
            timeRange.Range,
            timeRange.TimeAmount,
            timeRange.TimeUnit,
            NormalizeChartMetric(chartMetric),
            chartScale.Mode,
            chartTimeScale.Mode,
            chartScale.Minimum,
            chartScale.Maximum,
            NormalizeTab(tab)
        );
    }

    private static int GetRangeQueryLimit(ChartTimeRangeSelection range, string normalizedTab) =>
        normalizedTab == StationDetailTabs.Analytics
            ? GetAnalyticsQueryLimit(range.Span)
            : GetContextQueryLimit(range.Span);

    private static int GetAnalyticsQueryLimit(TimeSpan span) => span <= TimeSpan.FromHours(1) ? 1_000 : MaxAnalysisRows;

    private static int GetContextQueryLimit(TimeSpan span) =>
        span <= TimeSpan.FromHours(1) ? 600
        : span > TimeSpan.FromHours(24) ? MaxContextRows
        : 1_000;

    private static int FindLatestIndex(ProcessedWeatherReading[] rows)
    {
        int latestIndex = 0;
        for (int rowIndex = 1; rowIndex < rows.Length; rowIndex++)
        {
            if (rows[rowIndex].ObservedAtUtc > rows[latestIndex].ObservedAtUtc)
            {
                latestIndex = rowIndex;
            }
        }

        return latestIndex;
    }

    private static T[] SampleRows<T>(T[] rows, int maxRows)
    {
        if (rows.Length <= maxRows)
        {
            return rows;
        }

        var sampledRows = new T[maxRows];
        double step = (double)(rows.Length - 1) / (maxRows - 1);
        for (int rowIndex = 0; rowIndex < sampledRows.Length; rowIndex++)
        {
            sampledRows[rowIndex] = rows[(int)Math.Round(rowIndex * step)];
        }

        return sampledRows;
    }

    private static StationLatestView[] CreatePreviewReadingViews(ProcessedWeatherReading[] rows)
    {
        int previewCount = Math.Min(rows.Length, PreviewReadingCount);
        var views = new StationLatestView[previewCount];
        for (int rowIndex = 0; rowIndex < previewCount; rowIndex++)
        {
            views[rowIndex] = ViewMapping.ToView(in rows[rowIndex]);
        }

        return views;
    }

    private static string NormalizeChartMetric(string? metric) => StationChartCatalog.NormalizeMetric(metric);

    private static string NormalizeTab(string? tab) => StationDetailTabs.Normalize(tab);

    private static StationContextMetricsView BuildContextMetrics(in ProcessedWeatherReading latestReading) =>
        CreateContextMetrics(in latestReading, latestReading.PressureHPa, in latestReading);

    private static StationContextMetricsView BuildContextMetrics(ProcessedWeatherReading[] readings, int latestIndex)
    {
        ProcessedWeatherReading latestReading = readings[latestIndex];
        ProcessedWeatherReading oldestReading = readings[0];
        double pressureSumHPa = 0.0;
        int pressureCount = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            if (reading.HasPressure)
            {
                pressureSumHPa += reading.PressureHPa;
                pressureCount++;
            }

            if (reading.ObservedAtUtc < oldestReading.ObservedAtUtc)
            {
                oldestReading = reading;
            }
        }

        double baselinePressureHPa = pressureCount == 0 ? latestReading.PressureHPa : pressureSumHPa / pressureCount;
        return CreateContextMetrics(in latestReading, baselinePressureHPa, in oldestReading);
    }

    private static StationContextMetricsView CreateContextMetrics(
        in ProcessedWeatherReading latestReading,
        double baselinePressureHPa,
        in ProcessedWeatherReading oldestReading
    )
    {
        MeteorologyState latestMeteorology = latestReading.CalculateMeteorology();
        double? seaLevelPressureHPa =
            !latestReading.HasPressure
            || latestReading.Endpoint.ElevationM is not double elevationM
            || latestMeteorology.VirtualTemperatureC is not double virtualTemperatureC
                ? null
                : MeteorologyCalculator.CalculateSeaLevelPressureHPa(
                    latestReading.PressureHPa,
                    elevationM,
                    virtualTemperatureC
                );
        double? verticalSpeedMps =
            latestReading.PressureTrendHPa1h is not double pressureTrendHPa1h
            || !latestReading.HasPressure
            || latestMeteorology.VirtualTemperatureC is not double verticalTemperatureC
                ? null
                : MeteorologyCalculator.CalculateVerticalSpeedMps(
                    pressureTrendHPa1h,
                    latestReading.PressureHPa,
                    verticalTemperatureC
                );
        double? moistStaticEnergyKJKg =
            latestReading.Endpoint.ElevationM is not double moistStaticEnergyElevationM
            || !latestReading.HasTemperature
            || latestMeteorology.SpecificHumidityGKg is not double specificHumidityGKg
                ? null
                : MeteorologyCalculator.CalculateMoistStaticEnergyKJKg(
                    latestReading.TemperatureC,
                    specificHumidityGKg,
                    moistStaticEnergyElevationM
                );
        string? pressureTendencyClass = latestReading.PressureTrendHPa1h is not double tendencyPressureTrendHPa1h
            ? null
            : MeteorologyCalculator.ClassifyPressureTendency(tendencyPressureTrendHPa1h);
        double? pressureAnomalyHPa = latestReading.HasPressure
            ? MeteorologyCalculator.CalculatePressureAnomalyHPa(latestReading.PressureHPa, baselinePressureHPa)
            : null;
        string? weatherNowcast =
            latestReading.PressureTrendHPa1h is not double nowcastPressureTrendHPa1h || pressureAnomalyHPa is null
                ? null
                : MeteorologyCalculator.ClassifyShortRangeWeatherNowcast(
                    nowcastPressureTrendHPa1h,
                    pressureAnomalyHPa.Value,
                    latestReading.HasHumidity ? latestReading.HumidityPercent : null
                );

        double? relativeVerticalDisplacementM =
            oldestReading.HasPressure
            && latestReading.HasPressure
            && latestMeteorology.VirtualTemperatureC is double meanVirtualTemperatureC
                ? MeteorologyCalculator.CalculateRelativeVerticalDisplacementM(
                    oldestReading.PressureHPa,
                    latestReading.PressureHPa,
                    meanVirtualTemperatureC
                )
                : null;

        return new StationContextMetricsView(
            latestReading.Endpoint.ElevationM,
            seaLevelPressureHPa,
            pressureTendencyClass,
            pressureAnomalyHPa,
            weatherNowcast,
            relativeVerticalDisplacementM,
            verticalSpeedMps,
            moistStaticEnergyKJKg
        );
    }
}
