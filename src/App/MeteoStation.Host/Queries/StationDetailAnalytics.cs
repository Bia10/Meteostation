using System.Buffers;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;
using MeteoStation.Meteorology;

namespace MeteoStation.Host.Queries;

internal readonly record struct StationAnalyticsReading(
    ProcessedWeatherReading Reading,
    MeteorologyState Meteorology,
    double? SeaLevelPressureHPa,
    double? MoistStaticEnergyKJKg
);

internal static class StationDetailAnalytics
{
    internal static StationAnalyticsReading[] ProjectReadings(ProcessedWeatherReading[] readings)
    {
        if (readings.Length == 0)
        {
            return [];
        }

        var projected = new StationAnalyticsReading[readings.Length];
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            projected[rowIndex] = ProjectReading(in readings[rowIndex]);
        }

        return projected;
    }

    internal static StationMetricSummaryView[] BuildMetricSummaries(ProcessedWeatherReading[] readings) =>
        BuildMetricSummaries(ProjectReadings(readings));

    internal static StationMetricSummaryView[] BuildMetricSummaries(StationAnalyticsReading[] readings)
    {
        int temperatureMetric = Slot(SummaryMetric.Temperature);
        int humidityMetric = Slot(SummaryMetric.Humidity);
        int pressureMetric = Slot(SummaryMetric.Pressure);
        int gasResistanceMetric = Slot(SummaryMetric.GasResistance);
        int dewPointMetric = Slot(SummaryMetric.DewPoint);
        int absoluteHumidityMetric = Slot(SummaryMetric.AbsoluteHumidity);
        int vaporPressureDeficitMetric = Slot(SummaryMetric.VaporPressureDeficit);
        int pressureAltitudeMetric = Slot(SummaryMetric.PressureAltitude);
        int equivalentPotentialTemperatureMetric = Slot(SummaryMetric.EquivalentPotentialTemperature);
        int apparentTemperatureMetric = Slot(SummaryMetric.ApparentTemperature);
        int cloudBaseMetric = Slot(SummaryMetric.CloudBase);
        int condensationRiskMetric = Slot(SummaryMetric.CondensationRisk);
        int speedOfSoundMetric = Slot(SummaryMetric.SpeedOfSound);
        int seaLevelPressureMetric = Slot(SummaryMetric.SeaLevelPressure);
        int moistStaticEnergyMetric = Slot(SummaryMetric.MoistStaticEnergy);
        int radioRefractivityMetric = Slot(SummaryMetric.RadioRefractivity);
        int estimatedIaqMetric = Slot(SummaryMetric.EstimatedIaq);
        int humidityCompensatedGasScoreMetric = Slot(SummaryMetric.HumidityCompensatedGasScore);
        int gasLoadMetric = Slot(SummaryMetric.GasLoad);
        int estimatedEco2Metric = Slot(SummaryMetric.EstimatedEco2);
        int estimatedBvocMetric = Slot(SummaryMetric.EstimatedBvoc);
        int metricCount = Slot(SummaryMetric.Count);

        using var pointLease = new TimeSeriesPointBufferLease(metricCount, readings.Length);
        Span<int> counts = stackalloc int[metricCount];

        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            StationAnalyticsReading analytics = readings[rowIndex];
            ProcessedWeatherReading reading = analytics.Reading;
            DateTimeOffset observedAtUtc = reading.ObservedAtUtc;
            MeteorologyState meteorology = analytics.Meteorology;

            AddPoint(
                pointLease.GetBuffer(temperatureMetric),
                ref counts[temperatureMetric],
                observedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null
            );
            AddPoint(
                pointLease.GetBuffer(humidityMetric),
                ref counts[humidityMetric],
                observedAtUtc,
                reading.HasHumidity ? reading.HumidityPercent : null
            );
            AddPoint(
                pointLease.GetBuffer(pressureMetric),
                ref counts[pressureMetric],
                observedAtUtc,
                reading.HasPressure ? reading.PressureHPa : null
            );
            AddPoint(
                pointLease.GetBuffer(gasResistanceMetric),
                ref counts[gasResistanceMetric],
                observedAtUtc,
                reading.HasGasResistance ? reading.GasResistanceOhms : null
            );
            AddPoint(
                pointLease.GetBuffer(dewPointMetric),
                ref counts[dewPointMetric],
                observedAtUtc,
                meteorology.DewPointC
            );
            AddPoint(
                pointLease.GetBuffer(absoluteHumidityMetric),
                ref counts[absoluteHumidityMetric],
                observedAtUtc,
                meteorology.AbsoluteHumidityGM3
            );
            AddPoint(
                pointLease.GetBuffer(vaporPressureDeficitMetric),
                ref counts[vaporPressureDeficitMetric],
                observedAtUtc,
                meteorology.VaporPressureDeficitHPa
            );
            AddPoint(
                pointLease.GetBuffer(pressureAltitudeMetric),
                ref counts[pressureAltitudeMetric],
                observedAtUtc,
                meteorology.PressureAltitudeM
            );
            AddPoint(
                pointLease.GetBuffer(equivalentPotentialTemperatureMetric),
                ref counts[equivalentPotentialTemperatureMetric],
                observedAtUtc,
                meteorology.EquivalentPotentialTemperatureK
            );
            AddPoint(
                pointLease.GetBuffer(apparentTemperatureMetric),
                ref counts[apparentTemperatureMetric],
                observedAtUtc,
                meteorology.ApparentTemperatureC
            );
            AddPoint(
                pointLease.GetBuffer(cloudBaseMetric),
                ref counts[cloudBaseMetric],
                observedAtUtc,
                meteorology.CloudBaseEstimateM
            );
            AddPoint(
                pointLease.GetBuffer(condensationRiskMetric),
                ref counts[condensationRiskMetric],
                observedAtUtc,
                meteorology.CondensationRiskPercent
            );
            AddPoint(
                pointLease.GetBuffer(speedOfSoundMetric),
                ref counts[speedOfSoundMetric],
                observedAtUtc,
                meteorology.SpeedOfSoundMps
            );
            AddPoint(
                pointLease.GetBuffer(seaLevelPressureMetric),
                ref counts[seaLevelPressureMetric],
                observedAtUtc,
                analytics.SeaLevelPressureHPa
            );
            AddPoint(
                pointLease.GetBuffer(moistStaticEnergyMetric),
                ref counts[moistStaticEnergyMetric],
                observedAtUtc,
                analytics.MoistStaticEnergyKJKg
            );
            AddPoint(
                pointLease.GetBuffer(radioRefractivityMetric),
                ref counts[radioRefractivityMetric],
                observedAtUtc,
                meteorology.RadioRefractivityN
            );
            AddPoint(
                pointLease.GetBuffer(estimatedIaqMetric),
                ref counts[estimatedIaqMetric],
                observedAtUtc,
                meteorology.EstimatedIaqIndex
            );
            AddPoint(
                pointLease.GetBuffer(humidityCompensatedGasScoreMetric),
                ref counts[humidityCompensatedGasScoreMetric],
                observedAtUtc,
                meteorology.HumidityCompensatedGasScorePercent
            );
            AddPoint(
                pointLease.GetBuffer(gasLoadMetric),
                ref counts[gasLoadMetric],
                observedAtUtc,
                meteorology.GasLoadPercent
            );
            AddPoint(
                pointLease.GetBuffer(estimatedEco2Metric),
                ref counts[estimatedEco2Metric],
                observedAtUtc,
                meteorology.EstimatedEco2Ppm
            );
            AddPoint(
                pointLease.GetBuffer(estimatedBvocMetric),
                ref counts[estimatedBvocMetric],
                observedAtUtc,
                meteorology.EstimatedBvocPpm
            );
        }

        StationMetricSummaryView?[] metricSummaries =
        [
            CreateMetricSummary(
                "Temperature",
                "C",
                pointLease.GetBuffer(temperatureMetric)[..counts[temperatureMetric]]
            ),
            CreateMetricSummary("Humidity", "%", pointLease.GetBuffer(humidityMetric)[..counts[humidityMetric]], 70.0),
            CreateMetricSummary("Pressure", "hPa", pointLease.GetBuffer(pressureMetric)[..counts[pressureMetric]]),
            CreateMetricSummary(
                "Gas Resistance",
                "ohm",
                pointLease.GetBuffer(gasResistanceMetric)[..counts[gasResistanceMetric]]
            ),
            CreateMetricSummary("Dew Point", "C", pointLease.GetBuffer(dewPointMetric)[..counts[dewPointMetric]]),
            CreateMetricSummary(
                "Absolute Humidity",
                "g/m3",
                pointLease.GetBuffer(absoluteHumidityMetric)[..counts[absoluteHumidityMetric]]
            ),
            CreateMetricSummary(
                "VPD",
                "hPa",
                pointLease.GetBuffer(vaporPressureDeficitMetric)[..counts[vaporPressureDeficitMetric]]
            ),
            CreateMetricSummary(
                "Pressure Altitude",
                "m",
                pointLease.GetBuffer(pressureAltitudeMetric)[..counts[pressureAltitudeMetric]]
            ),
            CreateMetricSummary(
                "Equivalent Potential Temperature",
                "K",
                pointLease.GetBuffer(equivalentPotentialTemperatureMetric)[
                    ..counts[equivalentPotentialTemperatureMetric]
                ]
            ),
            CreateMetricSummary(
                "Apparent Temperature",
                "C",
                pointLease.GetBuffer(apparentTemperatureMetric)[..counts[apparentTemperatureMetric]]
            ),
            CreateMetricSummary(
                "Cloud-Base Proxy",
                "m",
                pointLease.GetBuffer(cloudBaseMetric)[..counts[cloudBaseMetric]]
            ),
            CreateMetricSummary(
                "Condensation Risk",
                "%",
                pointLease.GetBuffer(condensationRiskMetric)[..counts[condensationRiskMetric]],
                50.0
            ),
            CreateMetricSummary(
                "Speed of Sound",
                "m/s",
                pointLease.GetBuffer(speedOfSoundMetric)[..counts[speedOfSoundMetric]]
            ),
            CreateMetricSummary(
                "Sea-Level Pressure",
                "hPa",
                pointLease.GetBuffer(seaLevelPressureMetric)[..counts[seaLevelPressureMetric]]
            ),
            CreateMetricSummary(
                "Moist Static Energy",
                "kJ/kg",
                pointLease.GetBuffer(moistStaticEnergyMetric)[..counts[moistStaticEnergyMetric]]
            ),
            CreateMetricSummary(
                "Radio Refractivity",
                "N",
                pointLease.GetBuffer(radioRefractivityMetric)[..counts[radioRefractivityMetric]]
            ),
            CreateMetricSummary(
                "Estimated IAQ",
                "index",
                pointLease.GetBuffer(estimatedIaqMetric)[..counts[estimatedIaqMetric]]
            ),
            CreateMetricSummary(
                "Humidity-Compensated Gas Score",
                "%",
                pointLease.GetBuffer(humidityCompensatedGasScoreMetric)[..counts[humidityCompensatedGasScoreMetric]]
            ),
            CreateMetricSummary("Gas Load", "%", pointLease.GetBuffer(gasLoadMetric)[..counts[gasLoadMetric]]),
            CreateMetricSummary(
                "Estimated eCO2",
                "ppm",
                pointLease.GetBuffer(estimatedEco2Metric)[..counts[estimatedEco2Metric]]
            ),
            CreateMetricSummary(
                "Estimated bVOC",
                "ppm",
                pointLease.GetBuffer(estimatedBvocMetric)[..counts[estimatedBvocMetric]]
            ),
        ];

        return Compact(metricSummaries);
    }

    internal static StationAirQualityAssessmentView BuildAirQualityAssessment(ProcessedWeatherReading[] readings) =>
        new(MeteorologyTimeSeriesAnalyzer.AssessAirQuality(CreateObservations(readings)));

    internal static StationAirQualityAssessmentView BuildAirQualityAssessment(StationAnalyticsReading[] readings) =>
        new(MeteorologyTimeSeriesAnalyzer.AssessAirQuality(CreateObservations(readings)));

    internal static StationSignalAnalysisView[] BuildSignalAnalyses(ProcessedWeatherReading[] readings) =>
        BuildSignalAnalyses(ProjectReadings(readings));

    internal static StationSignalAnalysisView[] BuildSignalAnalyses(StationAnalyticsReading[] readings)
    {
        int temperatureSignal = Slot(SignalMetric.Temperature);
        int humiditySignal = Slot(SignalMetric.Humidity);
        int pressureSignal = Slot(SignalMetric.Pressure);
        int gasResistanceSignal = Slot(SignalMetric.GasResistance);
        int estimatedIaqSignal = Slot(SignalMetric.EstimatedIaq);
        int gasLoadSignal = Slot(SignalMetric.GasLoad);
        int signalCount = Slot(SignalMetric.Count);

        using var pointLease = new TimeSeriesPointBufferLease(signalCount, readings.Length);
        Span<int> counts = stackalloc int[signalCount];

        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            StationAnalyticsReading analytics = readings[rowIndex];
            ProcessedWeatherReading reading = analytics.Reading;
            DateTimeOffset observedAtUtc = reading.ObservedAtUtc;
            MeteorologyState meteorology = analytics.Meteorology;

            AddPoint(
                pointLease.GetBuffer(temperatureSignal),
                ref counts[temperatureSignal],
                observedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null
            );
            AddPoint(
                pointLease.GetBuffer(humiditySignal),
                ref counts[humiditySignal],
                observedAtUtc,
                reading.HasHumidity ? reading.HumidityPercent : null
            );
            AddPoint(
                pointLease.GetBuffer(pressureSignal),
                ref counts[pressureSignal],
                observedAtUtc,
                reading.HasPressure ? reading.PressureHPa : null
            );
            AddPoint(
                pointLease.GetBuffer(gasResistanceSignal),
                ref counts[gasResistanceSignal],
                observedAtUtc,
                reading.HasGasResistance ? reading.GasResistanceOhms : null
            );
            AddPoint(
                pointLease.GetBuffer(estimatedIaqSignal),
                ref counts[estimatedIaqSignal],
                observedAtUtc,
                meteorology.EstimatedIaqIndex
            );
            AddPoint(
                pointLease.GetBuffer(gasLoadSignal),
                ref counts[gasLoadSignal],
                observedAtUtc,
                meteorology.GasLoadPercent
            );
        }

        StationSignalAnalysisView?[] signalAnalyses =
        [
            CreateSignalAnalysis("Temperature", pointLease.GetBuffer(temperatureSignal)[..counts[temperatureSignal]]),
            CreateSignalAnalysis("Humidity", pointLease.GetBuffer(humiditySignal)[..counts[humiditySignal]]),
            CreateSignalAnalysis("Pressure", pointLease.GetBuffer(pressureSignal)[..counts[pressureSignal]]),
            CreateSignalAnalysis(
                "Gas Resistance",
                pointLease.GetBuffer(gasResistanceSignal)[..counts[gasResistanceSignal]]
            ),
            CreateSignalAnalysis(
                "Estimated IAQ",
                pointLease.GetBuffer(estimatedIaqSignal)[..counts[estimatedIaqSignal]]
            ),
            CreateSignalAnalysis("Gas Load", pointLease.GetBuffer(gasLoadSignal)[..counts[gasLoadSignal]]),
        ];

        return Compact(signalAnalyses);
    }

    internal static StationMetricRelationshipView[] BuildMetricRelationships(ProcessedWeatherReading[] readings) =>
        BuildMetricRelationships(ProjectReadings(readings));

    internal static StationMetricRelationshipView[] BuildMetricRelationships(StationAnalyticsReading[] readings)
    {
        StationMetricRelationshipView?[] metricRelationships =
        [
            CreateMetricRelationship(
                "Temperature",
                "Humidity",
                readings,
                RelationshipMetric.Temperature,
                RelationshipMetric.Humidity
            ),
            CreateMetricRelationship(
                "Humidity",
                "Gas Resistance",
                readings,
                RelationshipMetric.Humidity,
                RelationshipMetric.GasResistance
            ),
            CreateMetricRelationship(
                "Pressure",
                "Temperature",
                readings,
                RelationshipMetric.Pressure,
                RelationshipMetric.Temperature
            ),
            CreateMetricRelationship(
                "Absolute Humidity",
                "Gas Resistance",
                readings,
                RelationshipMetric.AbsoluteHumidity,
                RelationshipMetric.GasResistance
            ),
        ];

        return Compact(metricRelationships);
    }

    internal static StationDetectedEventView[] BuildDetectedEvents(ProcessedWeatherReading[] readings) =>
        BuildDetectedEvents(ProjectReadings(readings));

    internal static StationDetectedEventView[] BuildDetectedEvents(StationAnalyticsReading[] readings)
    {
        MeteorologyObservation[] observations = CreateObservations(readings);

        MeteorologyDetectedEvent[] detectedEvents = MeteorologyTimeSeriesAnalyzer.DetectEvents(observations);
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

    private static StationMetricSummaryView? CreateMetricSummary(
        string label,
        string unit,
        ReadOnlySpan<TimeSeriesPoint> points,
        double? exceedanceThreshold = null
    )
    {
        TimeSeriesStatistics? statistics = MeteorologyTimeSeriesAnalyzer.CalculateStatistics(
            points,
            exceedanceThreshold
        );

        return statistics is null ? null : new StationMetricSummaryView(label, unit, statistics.Value);
    }

    private static StationMetricRelationshipView? CreateMetricRelationship(
        string leftLabel,
        string rightLabel,
        StationAnalyticsReading[] readings,
        RelationshipMetric leftMetric,
        RelationshipMetric rightMetric
    )
    {
        if (readings.Length == 0)
        {
            return null;
        }

        using var pointLease = new TimeSeriesPointBufferLease(2, readings.Length);
        Span<TimeSeriesPoint> leftPoints = pointLease.GetBuffer(0);
        Span<TimeSeriesPoint> rightPoints = pointLease.GetBuffer(1);
        int pointCount = 0;
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            StationAnalyticsReading analytics = readings[rowIndex];
            ProcessedWeatherReading reading = analytics.Reading;
            if (
                !TryGetRelationshipMetricValue(analytics, leftMetric, out double leftValue)
                || !TryGetRelationshipMetricValue(analytics, rightMetric, out double rightValue)
            )
            {
                continue;
            }

            leftPoints[pointCount] = new TimeSeriesPoint(reading.ObservedAtUtc, leftValue);
            rightPoints[pointCount] = new TimeSeriesPoint(reading.ObservedAtUtc, rightValue);
            pointCount++;
        }

        if (pointCount == 0)
        {
            return null;
        }

        TimeSeriesCorrelation? correlation = MeteorologyTimeSeriesAnalyzer.CalculateCorrelation(
            leftPoints[..pointCount],
            rightPoints[..pointCount]
        );

        return correlation is null ? null : new StationMetricRelationshipView(leftLabel, rightLabel, correlation.Value);
    }

    private static bool TryGetRelationshipMetricValue(
        StationAnalyticsReading analytics,
        RelationshipMetric metric,
        out double value
    )
    {
        ProcessedWeatherReading reading = analytics.Reading;
        switch (metric)
        {
            case RelationshipMetric.Temperature when reading.HasTemperature:
                value = reading.TemperatureC;
                return true;
            case RelationshipMetric.Humidity when reading.HasHumidity:
                value = reading.HumidityPercent;
                return true;
            case RelationshipMetric.Pressure when reading.HasPressure:
                value = reading.PressureHPa;
                return true;
            case RelationshipMetric.GasResistance when reading.HasGasResistance:
                value = reading.GasResistanceOhms;
                return true;
            case RelationshipMetric.AbsoluteHumidity:
                if (analytics.Meteorology.AbsoluteHumidityGM3 is double absoluteHumidity)
                {
                    value = absoluteHumidity;
                    return true;
                }

                break;
        }

        value = 0.0;
        return false;
    }

    private static StationSignalAnalysisView? CreateSignalAnalysis(string label, ReadOnlySpan<TimeSeriesPoint> points)
    {
        TimeSeriesSignalAnalysis? analysis = MeteorologyTimeSeriesAnalyzer.AnalyzeSignal(points);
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

    private static void AddPoint(
        Span<TimeSeriesPoint> points,
        ref int pointCount,
        DateTimeOffset observedAtUtc,
        double? value
    )
    {
        if (value is not double pointValue)
        {
            return;
        }

        points[pointCount] = new TimeSeriesPoint(observedAtUtc, pointValue);
        pointCount++;
    }

    private static MeteorologyObservation[] CreateObservations(StationAnalyticsReading[] readings)
    {
        var observations = new MeteorologyObservation[readings.Length];
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            StationAnalyticsReading analytics = readings[rowIndex];
            ProcessedWeatherReading reading = analytics.Reading;
            observations[rowIndex] = new MeteorologyObservation(
                reading.ObservedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null,
                reading.HasHumidity ? reading.HumidityPercent : null,
                reading.HasPressure ? reading.PressureHPa : null,
                reading.HasGasResistance ? reading.GasResistanceOhms : null,
                analytics.Meteorology
            );
        }

        return observations;
    }

    private static MeteorologyObservation[] CreateObservations(ProcessedWeatherReading[] readings)
    {
        var observations = new MeteorologyObservation[readings.Length];
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            observations[rowIndex] = new MeteorologyObservation(
                reading.ObservedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null,
                reading.HasHumidity ? reading.HumidityPercent : null,
                reading.HasPressure ? reading.PressureHPa : null,
                reading.HasGasResistance ? reading.GasResistanceOhms : null,
                reading.CalculateMeteorology()
            );
        }

        return observations;
    }

    private static StationAnalyticsReading ProjectReading(in ProcessedWeatherReading reading)
    {
        MeteorologyState meteorology = reading.CalculateMeteorology();
        double? seaLevelPressureHPa =
            !reading.HasPressure
            || reading.Endpoint.ElevationM is not double elevationM
            || meteorology.VirtualTemperatureC is not double virtualTemperatureC
                ? null
                : MeteorologyCalculator.CalculateSeaLevelPressureHPa(
                    reading.PressureHPa,
                    elevationM,
                    virtualTemperatureC
                );
        double? moistStaticEnergyKJKg =
            reading.Endpoint.ElevationM is not double moistStaticEnergyElevationM
            || !reading.HasTemperature
            || meteorology.SpecificHumidityGKg is not double specificHumidityGKg
                ? null
                : MeteorologyCalculator.CalculateMoistStaticEnergyKJKg(
                    reading.TemperatureC,
                    specificHumidityGKg,
                    moistStaticEnergyElevationM
                );

        return new(reading, meteorology, seaLevelPressureHPa, moistStaticEnergyKJKg);
    }

    private readonly struct TimeSeriesPointBufferLease : IDisposable
    {
        private readonly TimeSeriesPoint[] _buffer;
        private readonly int _bufferLength;

        public TimeSeriesPointBufferLease(int bufferCount, int minimumLength)
        {
            _bufferLength = minimumLength;
            _buffer =
                bufferCount == 0 || minimumLength == 0
                    ? []
                    : ArrayPool<TimeSeriesPoint>.Shared.Rent(checked(bufferCount * minimumLength));
        }

        public Span<TimeSeriesPoint> GetBuffer(int bufferIndex)
        {
            if (_bufferLength == 0)
            {
                return [];
            }

            return _buffer.AsSpan(bufferIndex * _bufferLength, _bufferLength);
        }

        public void Dispose()
        {
            if (_buffer.Length != 0)
            {
                ArrayPool<TimeSeriesPoint>.Shared.Return(_buffer);
            }
        }
    }

    private enum RelationshipMetric : byte
    {
        Temperature,
        Humidity,
        Pressure,
        GasResistance,
        AbsoluteHumidity,
    }

    private static int Slot(SummaryMetric metric) => (int)metric;

    private static int Slot(SignalMetric metric) => (int)metric;

    private enum SummaryMetric : byte
    {
        Temperature,
        Humidity,
        Pressure,
        GasResistance,
        DewPoint,
        AbsoluteHumidity,
        VaporPressureDeficit,
        PressureAltitude,
        EquivalentPotentialTemperature,
        ApparentTemperature,
        CloudBase,
        CondensationRisk,
        SpeedOfSound,
        SeaLevelPressure,
        MoistStaticEnergy,
        RadioRefractivity,
        EstimatedIaq,
        HumidityCompensatedGasScore,
        GasLoad,
        EstimatedEco2,
        EstimatedBvoc,
        Count,
    }

    private enum SignalMetric : byte
    {
        Temperature,
        Humidity,
        Pressure,
        GasResistance,
        EstimatedIaq,
        GasLoad,
        Count,
    }
}
