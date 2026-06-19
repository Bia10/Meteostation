using System.Globalization;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;
using MeteoStation.Meterology;

namespace MeteoStation.Host.Queries;

public static class StationDetailQuery
{
    private const string DefaultChartMetric = "temperature";
    private const int PreviewReadingCount = 6;
    private const int MaxContextRows = 2_000;
    private const int MaxAnalysisRows = 2_000;
    private const int MaxSignalAnalysisRows = 384;
    private const int MaxRelationshipRows = 1_000;
    private static readonly StationChartMetricView[] ChartMetrics =
    [
        new("temperature", "Temperature"),
        new("humidity", "Humidity"),
        new("pressure", "Pressure"),
        new("gas_score_percent", "Gas Score"),
        new("dew_point_c", "Dew Point"),
        new("vpd", "VPD"),
        new("apparent_temperature_c", "Apparent Temp"),
        new("estimated_iaq_index", "Estimated IAQ"),
    ];

    public static async ValueTask<StationDetailView?> LoadAsync(
        string stationId,
        string? range,
        string? chartMetric,
        string? tab,
        IReadingStore readings,
        CancellationToken cancellationToken
    )
    {
        string normalizedChartMetric = NormalizeChartMetric(chartMetric);
        (TimeSpan span, string normalizedRange) = NormalizeRange(range);
        string normalizedTab = NormalizeTab(tab);

        DateTimeOffset generatedAtUtc = DateTimeOffset.UtcNow;
        DateTimeOffset fromUtc = generatedAtUtc - span;
        var latestReading = await readings.GetLatestAsync(stationId, cancellationToken);
        if (latestReading is null)
        {
            return null;
        }

        ProcessedWeatherReading[] rows = [latestReading.Value];
        if (RequiresRangeRows(normalizedTab))
        {
            rows = await readings.QueryAsync(
                stationId,
                fromUtc,
                generatedAtUtc,
                GetRangeQueryLimit(normalizedRange, normalizedTab),
                cancellationToken
            );
        }

        if (rows.Length == 0)
        {
            rows = [latestReading.Value];
        }

        ProcessedWeatherReading latestReadingInRange = rows[FindLatestIndex(rows)];
        var analysisRows = SampleRows(rows, MaxAnalysisRows);
        int analysisLatestIndex = FindLatestIndex(analysisRows);
        StationLatestView[] readingViews = CreatePreviewReadingViews(rows);
        var contextMetrics =
            normalizedTab == "atmosphere"
                ? BuildContextMetrics(analysisRows, analysisLatestIndex)
                : BuildContextMetrics([latestReading.Value], 0);
        var airQualityAssessment =
            normalizedTab == "air"
                ? BuildAirQualityAssessment(analysisRows)
                : new StationAirQualityAssessmentView(default);
        StationMetricSummaryView[] metricSummaries = [];
        StationSignalAnalysisView[] signalAnalyses = [];
        StationMetricRelationshipView[] metricRelationships = [];
        StationDetectedEventView[] detectedEvents = [];
        if (normalizedTab == "analytics")
        {
            metricSummaries = BuildMetricSummaries(analysisRows);
            signalAnalyses = BuildSignalAnalyses(SampleRows(analysisRows, MaxSignalAnalysisRows));
            metricRelationships = BuildMetricRelationships(SampleRows(analysisRows, MaxRelationshipRows));
            detectedEvents = BuildDetectedEvents(analysisRows);
        }

        return new StationDetailView(
            generatedAtUtc,
            stationId,
            normalizedRange,
            normalizedChartMetric,
            ChartMetrics,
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
        string? chartMetric,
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

        return new StationDetailShellView(
            DateTimeOffset.UtcNow,
            stationId,
            NormalizeRange(range).Label,
            NormalizeChartMetric(chartMetric),
            NormalizeTab(tab)
        );
    }

    private static (TimeSpan Span, string Label) NormalizeRange(string? range) =>
        range switch
        {
            "1h" => (TimeSpan.FromHours(1), "1h"),
            "7d" => (TimeSpan.FromDays(7), "7d"),
            _ => (TimeSpan.FromHours(24), "24h"),
        };

    private static bool RequiresRangeRows(string normalizedTab) =>
        normalizedTab is "atmosphere" or "air" or "analytics";

    private static int GetRangeQueryLimit(string rangeLabel, string normalizedTab) =>
        normalizedTab == "analytics" ? GetAnalyticsQueryLimit(rangeLabel) : GetContextQueryLimit(rangeLabel);

    private static int GetAnalyticsQueryLimit(string rangeLabel) =>
        rangeLabel switch
        {
            "1h" => 1_000,
            "7d" => MaxAnalysisRows,
            _ => MaxAnalysisRows,
        };

    private static int GetContextQueryLimit(string rangeLabel) =>
        rangeLabel switch
        {
            "1h" => 600,
            "7d" => MaxContextRows,
            _ => 1_000,
        };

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

    private static ProcessedWeatherReading[] SampleRows(ProcessedWeatherReading[] rows, int maxRows)
    {
        if (rows.Length <= maxRows)
        {
            return rows;
        }

        var sampledRows = new ProcessedWeatherReading[maxRows];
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

    private static string NormalizeChartMetric(string? metric)
    {
        if (string.IsNullOrWhiteSpace(metric))
        {
            return DefaultChartMetric;
        }

        for (int metricIndex = 0; metricIndex < ChartMetrics.Length; metricIndex++)
        {
            if (string.Equals(ChartMetrics[metricIndex].Metric, metric, StringComparison.OrdinalIgnoreCase))
            {
                return ChartMetrics[metricIndex].Metric;
            }
        }

        return DefaultChartMetric;
    }

    private static string NormalizeTab(string? tab) =>
        tab switch
        {
            "details" => "details",
            "moisture" => "moisture",
            "atmosphere" => "atmosphere",
            "air" => "air",
            "analytics" => "analytics",
            _ => "charts",
        };

    private static StationMetricSummaryView[] BuildMetricSummaries(ProcessedWeatherReading[] readings)
    {
        StationMetricSummaryView?[] metricSummaries =
        [
            CreateMetricSummary(
                "Temperature",
                "C",
                readings,
                static reading => reading.HasTemperature ? reading.TemperatureC : null
            ),
            CreateMetricSummary(
                "Humidity",
                "%",
                readings,
                static reading => reading.HasHumidity ? reading.HumidityPercent : null,
                70.0
            ),
            CreateMetricSummary(
                "Pressure",
                "hPa",
                readings,
                static reading => reading.HasPressure ? reading.PressureHPa : null
            ),
            CreateMetricSummary(
                "Gas Resistance",
                "ohm",
                readings,
                static reading => reading.HasGasResistance ? reading.GasResistanceOhms : null
            ),
            CreateMetricSummary("Dew Point", "C", readings, static reading => reading.Meterology.DewPointC),
            CreateMetricSummary(
                "Absolute Humidity",
                "g/m3",
                readings,
                static reading => reading.Meterology.AbsoluteHumidityGM3
            ),
            CreateMetricSummary("VPD", "hPa", readings, static reading => reading.Meterology.VaporPressureDeficitHPa),
            CreateMetricSummary(
                "Pressure Altitude",
                "m",
                readings,
                static reading => reading.Meterology.PressureAltitudeM
            ),
            CreateMetricSummary(
                "Equivalent Potential Temperature",
                "K",
                readings,
                static reading => reading.Meterology.EquivalentPotentialTemperatureK
            ),
            CreateMetricSummary(
                "Apparent Temperature",
                "C",
                readings,
                static reading => reading.Meterology.ApparentTemperatureC
            ),
            CreateMetricSummary(
                "Cloud-Base Proxy",
                "m",
                readings,
                static reading => reading.Meterology.CloudBaseEstimateM
            ),
            CreateMetricSummary(
                "Condensation Risk",
                "%",
                readings,
                static reading => reading.Meterology.CondensationRiskPercent,
                50.0
            ),
            CreateMetricSummary(
                "Speed of Sound",
                "m/s",
                readings,
                static reading => reading.Meterology.SpeedOfSoundMps
            ),
            CreateMetricSummary(
                "Sea-Level Pressure",
                "hPa",
                readings,
                static reading =>
                    reading.Endpoint.ElevationM is not double elevationM
                    || reading.Meterology.VirtualTemperatureC is not double virtualTemperatureC
                        ? null
                        : MeterologyCalculator.CalculateSeaLevelPressureHPa(
                            reading.PressureHPa,
                            elevationM,
                            virtualTemperatureC
                        )
            ),
            CreateMetricSummary(
                "Moist Static Energy",
                "kJ/kg",
                readings,
                static reading =>
                    reading.Endpoint.ElevationM is not double elevationM
                    || !reading.HasTemperature
                    || reading.Meterology.SpecificHumidityGKg is not double specificHumidityGKg
                        ? null
                        : MeterologyCalculator.CalculateMoistStaticEnergyKJKg(
                            reading.TemperatureC,
                            specificHumidityGKg,
                            elevationM
                        )
            ),
            CreateMetricSummary(
                "Radio Refractivity",
                "N",
                readings,
                static reading => reading.Meterology.RadioRefractivityN
            ),
            CreateMetricSummary(
                "Estimated IAQ",
                "index",
                readings,
                static reading => reading.Meterology.EstimatedIaqIndex
            ),
            CreateMetricSummary(
                "Humidity-Compensated Gas Score",
                "%",
                readings,
                static reading => reading.Meterology.HumidityCompensatedGasScorePercent
            ),
            CreateMetricSummary("Gas Load", "%", readings, static reading => reading.Meterology.GasLoadPercent),
            CreateMetricSummary(
                "Estimated eCO2",
                "ppm",
                readings,
                static reading => reading.Meterology.EstimatedEco2Ppm
            ),
            CreateMetricSummary(
                "Estimated bVOC",
                "ppm",
                readings,
                static reading => reading.Meterology.EstimatedBvocPpm
            ),
        ];

        return Compact(metricSummaries);
    }

    private static StationAirQualityAssessmentView BuildAirQualityAssessment(ProcessedWeatherReading[] readings) =>
        new(MeterologyTimeSeriesAnalyzer.AssessAirQuality(CreateObservations(readings)));

    private static StationSignalAnalysisView[] BuildSignalAnalyses(ProcessedWeatherReading[] readings)
    {
        StationSignalAnalysisView?[] signalAnalyses =
        [
            CreateSignalAnalysis(
                "Temperature",
                readings,
                static reading => reading.HasTemperature ? reading.TemperatureC : null
            ),
            CreateSignalAnalysis(
                "Humidity",
                readings,
                static reading => reading.HasHumidity ? reading.HumidityPercent : null
            ),
            CreateSignalAnalysis(
                "Pressure",
                readings,
                static reading => reading.HasPressure ? reading.PressureHPa : null
            ),
            CreateSignalAnalysis(
                "Gas Resistance",
                readings,
                static reading => reading.HasGasResistance ? reading.GasResistanceOhms : null
            ),
            CreateSignalAnalysis("Estimated IAQ", readings, static reading => reading.Meterology.EstimatedIaqIndex),
            CreateSignalAnalysis("Gas Load", readings, static reading => reading.Meterology.GasLoadPercent),
        ];

        return Compact(signalAnalyses);
    }

    private static StationMetricRelationshipView[] BuildMetricRelationships(ProcessedWeatherReading[] readings)
    {
        StationMetricRelationshipView?[] metricRelationships =
        [
            CreateMetricRelationship(
                "Temperature",
                "Humidity",
                readings,
                static reading => reading.HasTemperature ? reading.TemperatureC : null,
                static reading => reading.HasHumidity ? reading.HumidityPercent : null
            ),
            CreateMetricRelationship(
                "Humidity",
                "Gas Resistance",
                readings,
                static reading => reading.HasHumidity ? reading.HumidityPercent : null,
                static reading => reading.HasGasResistance ? reading.GasResistanceOhms : null
            ),
            CreateMetricRelationship(
                "Pressure",
                "Temperature",
                readings,
                static reading => reading.HasPressure ? reading.PressureHPa : null,
                static reading => reading.HasTemperature ? reading.TemperatureC : null
            ),
            CreateMetricRelationship(
                "Absolute Humidity",
                "Gas Resistance",
                readings,
                static reading => reading.Meterology.AbsoluteHumidityGM3,
                static reading => reading.HasGasResistance ? reading.GasResistanceOhms : null
            ),
        ];

        return Compact(metricRelationships);
    }

    private static StationContextMetricsView BuildContextMetrics(ProcessedWeatherReading[] readings, int latestIndex)
    {
        ProcessedWeatherReading latestReading = readings[latestIndex];
        double? seaLevelPressureHPa =
            latestReading.Endpoint.ElevationM is not double elevationM
            || latestReading.Meterology.VirtualTemperatureC is not double virtualTemperatureC
                ? null
                : MeterologyCalculator.CalculateSeaLevelPressureHPa(
                    latestReading.PressureHPa,
                    elevationM,
                    virtualTemperatureC
                );
        double? verticalSpeedMps =
            latestReading.PressureTrendHPa1h is not double pressureTrendHPa1h
            || !latestReading.HasPressure
            || latestReading.Meterology.VirtualTemperatureC is not double verticalTemperatureC
                ? null
                : MeterologyCalculator.CalculateVerticalSpeedMps(
                    pressureTrendHPa1h,
                    latestReading.PressureHPa,
                    verticalTemperatureC
                );
        double? moistStaticEnergyKJKg =
            latestReading.Endpoint.ElevationM is not double moistStaticEnergyElevationM
            || !latestReading.HasTemperature
            || latestReading.Meterology.SpecificHumidityGKg is not double specificHumidityGKg
                ? null
                : MeterologyCalculator.CalculateMoistStaticEnergyKJKg(
                    latestReading.TemperatureC,
                    specificHumidityGKg,
                    moistStaticEnergyElevationM
                );
        ProcessedWeatherReading oldestReading = readings[0];
        double pressureSumHPa = 0.0;
        int pressureCount = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ProcessedWeatherReading reading = readings[rowIndex];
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
        string? pressureTendencyClass = latestReading.PressureTrendHPa1h is not double tendencyPressureTrendHPa1h
            ? null
            : MeterologyCalculator.ClassifyPressureTendency(tendencyPressureTrendHPa1h);
        double? pressureAnomalyHPa = latestReading.HasPressure
            ? MeterologyCalculator.CalculatePressureAnomalyHPa(latestReading.PressureHPa, baselinePressureHPa)
            : null;
        string? weatherNowcast =
            latestReading.PressureTrendHPa1h is not double nowcastPressureTrendHPa1h || pressureAnomalyHPa is null
                ? null
                : MeterologyCalculator.ClassifyShortRangeWeatherNowcast(
                    nowcastPressureTrendHPa1h,
                    pressureAnomalyHPa.Value,
                    latestReading.HasHumidity ? latestReading.HumidityPercent : null
                );

        double? relativeVerticalDisplacementM =
            oldestReading.HasPressure
            && latestReading.HasPressure
            && latestReading.Meterology.VirtualTemperatureC is double meanVirtualTemperatureC
                ? MeterologyCalculator.CalculateRelativeVerticalDisplacementM(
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

    private static StationMetricSummaryView? CreateMetricSummary(
        string label,
        string unit,
        ProcessedWeatherReading[] readings,
        Func<ProcessedWeatherReading, double?> valueSelector,
        double? exceedanceThreshold = null
    )
    {
        TimeSeriesPoint[] points = CreateTimeSeriesPoints(readings, valueSelector);
        TimeSeriesStatistics? statistics = MeterologyTimeSeriesAnalyzer.CalculateStatistics(
            points,
            exceedanceThreshold
        );

        return statistics is null ? null : new StationMetricSummaryView(label, unit, statistics.Value);
    }

    private static StationMetricRelationshipView? CreateMetricRelationship(
        string leftLabel,
        string rightLabel,
        ProcessedWeatherReading[] readings,
        Func<ProcessedWeatherReading, double?> leftValueSelector,
        Func<ProcessedWeatherReading, double?> rightValueSelector
    )
    {
        int pointCount = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            if (leftValueSelector(readings[rowIndex]) is not null && rightValueSelector(readings[rowIndex]) is not null)
            {
                pointCount++;
            }
        }

        if (pointCount == 0)
        {
            return null;
        }

        var leftPoints = new TimeSeriesPoint[pointCount];
        var rightPoints = new TimeSeriesPoint[pointCount];
        int pointIndex = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            if (
                leftValueSelector(readings[rowIndex]) is not double leftValue
                || rightValueSelector(readings[rowIndex]) is not double rightValue
            )
            {
                continue;
            }

            leftPoints[pointIndex] = new TimeSeriesPoint(readings[rowIndex].ObservedAtUtc, leftValue);
            rightPoints[pointIndex] = new TimeSeriesPoint(readings[rowIndex].ObservedAtUtc, rightValue);
            pointIndex++;
        }

        TimeSeriesCorrelation? correlation = MeterologyTimeSeriesAnalyzer.CalculateCorrelation(leftPoints, rightPoints);

        return correlation is null ? null : new StationMetricRelationshipView(leftLabel, rightLabel, correlation.Value);
    }

    private static StationSignalAnalysisView? CreateSignalAnalysis(
        string label,
        ProcessedWeatherReading[] readings,
        Func<ProcessedWeatherReading, double?> valueSelector
    )
    {
        TimeSeriesPoint[] points = CreateTimeSeriesPoints(readings, valueSelector);
        TimeSeriesSignalAnalysis? analysis = MeterologyTimeSeriesAnalyzer.AnalyzeSignal(points);
        return analysis is null ? null : new StationSignalAnalysisView(label, analysis.Value);
    }

    private static T[] Compact<T>(ReadOnlySpan<T?> values)
        where T : struct
    {
        int count = 0;
        for (int valueIndex = 0; valueIndex < values.Length; valueIndex++)
        {
            if (values[valueIndex].HasValue)
            {
                count++;
            }
        }

        if (count == 0)
        {
            return [];
        }

        var compactedValues = new T[count];
        int compactedIndex = 0;
        for (int valueIndex = 0; valueIndex < values.Length; valueIndex++)
        {
            if (values[valueIndex] is T value)
            {
                compactedValues[compactedIndex] = value;
                compactedIndex++;
            }
        }

        return compactedValues;
    }

    private static TimeSeriesPoint[] CreateTimeSeriesPoints(
        ProcessedWeatherReading[] readings,
        Func<ProcessedWeatherReading, double?> valueSelector
    )
    {
        int pointCount = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            if (valueSelector(readings[rowIndex]) is not null)
            {
                pointCount++;
            }
        }

        if (pointCount == 0)
        {
            return [];
        }

        var points = new TimeSeriesPoint[pointCount];
        int pointIndex = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ProcessedWeatherReading reading = readings[rowIndex];
            if (valueSelector(reading) is double value)
            {
                points[pointIndex] = new TimeSeriesPoint(reading.ObservedAtUtc, value);
                pointIndex++;
            }
        }

        return points;
    }

    private static StationDetectedEventView[] BuildDetectedEvents(ProcessedWeatherReading[] readings)
    {
        MeterologyObservation[] observations = CreateObservations(readings);

        MeterologyDetectedEvent[] detectedEvents = MeterologyTimeSeriesAnalyzer.DetectEvents(observations);
        var eventViews = new StationDetectedEventView[detectedEvents.Length];
        for (int eventIndex = 0; eventIndex < detectedEvents.Length; eventIndex++)
        {
            eventViews[eventIndex] = new StationDetectedEventView(
                detectedEvents[eventIndex].ObservedAtUtc,
                detectedEvents[eventIndex].Title,
                detectedEvents[eventIndex].Description
            );
        }

        return eventViews;
    }

    private static MeterologyObservation[] CreateObservations(ProcessedWeatherReading[] readings)
    {
        var observations = new MeterologyObservation[readings.Length];
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ProcessedWeatherReading reading = readings[rowIndex];
            observations[rowIndex] = new MeterologyObservation(
                reading.ObservedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null,
                reading.HasHumidity ? reading.HumidityPercent : null,
                reading.HasPressure ? reading.PressureHPa : null,
                reading.HasGasResistance ? reading.GasResistanceOhms : null,
                reading.Meterology
            );
        }

        return observations;
    }
}
