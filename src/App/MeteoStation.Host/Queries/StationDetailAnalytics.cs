using System.Buffers;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;
using MeteoStation.Meterology;

namespace MeteoStation.Host.Queries;

internal static class StationDetailAnalytics
{
    internal static StationMetricSummaryView[] BuildMetricSummaries(ProcessedWeatherReading[] readings)
    {
        const int temperatureMetric = 0;
        const int humidityMetric = 1;
        const int pressureMetric = 2;
        const int gasResistanceMetric = 3;
        const int dewPointMetric = 4;
        const int absoluteHumidityMetric = 5;
        const int vaporPressureDeficitMetric = 6;
        const int pressureAltitudeMetric = 7;
        const int equivalentPotentialTemperatureMetric = 8;
        const int apparentTemperatureMetric = 9;
        const int cloudBaseMetric = 10;
        const int condensationRiskMetric = 11;
        const int speedOfSoundMetric = 12;
        const int seaLevelPressureMetric = 13;
        const int moistStaticEnergyMetric = 14;
        const int radioRefractivityMetric = 15;
        const int estimatedIaqMetric = 16;
        const int humidityCompensatedGasScoreMetric = 17;
        const int gasLoadMetric = 18;
        const int estimatedEco2Metric = 19;
        const int estimatedBvocMetric = 20;

        using var pointLease = new TimeSeriesPointBufferLease(21, readings.Length);
        Span<int> counts = stackalloc int[21];

        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            DateTimeOffset observedAtUtc = reading.ObservedAtUtc;
            MeterologyState meterology = reading.CalculateMeterology();
            double? seaLevelPressureHPa =
                reading.Endpoint.ElevationM is not double elevationM
                || meterology.VirtualTemperatureC is not double virtualTemperatureC
                    ? null
                    : MeterologyCalculator.CalculateSeaLevelPressureHPa(
                        reading.PressureHPa,
                        elevationM,
                        virtualTemperatureC
                    );
            double? moistStaticEnergyKJKg =
                reading.Endpoint.ElevationM is not double moistStaticEnergyElevationM
                || !reading.HasTemperature
                || meterology.SpecificHumidityGKg is not double specificHumidityGKg
                    ? null
                    : MeterologyCalculator.CalculateMoistStaticEnergyKJKg(
                        reading.TemperatureC,
                        specificHumidityGKg,
                        moistStaticEnergyElevationM
                    );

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
                meterology.DewPointC
            );
            AddPoint(
                pointLease.GetBuffer(absoluteHumidityMetric),
                ref counts[absoluteHumidityMetric],
                observedAtUtc,
                meterology.AbsoluteHumidityGM3
            );
            AddPoint(
                pointLease.GetBuffer(vaporPressureDeficitMetric),
                ref counts[vaporPressureDeficitMetric],
                observedAtUtc,
                meterology.VaporPressureDeficitHPa
            );
            AddPoint(
                pointLease.GetBuffer(pressureAltitudeMetric),
                ref counts[pressureAltitudeMetric],
                observedAtUtc,
                meterology.PressureAltitudeM
            );
            AddPoint(
                pointLease.GetBuffer(equivalentPotentialTemperatureMetric),
                ref counts[equivalentPotentialTemperatureMetric],
                observedAtUtc,
                meterology.EquivalentPotentialTemperatureK
            );
            AddPoint(
                pointLease.GetBuffer(apparentTemperatureMetric),
                ref counts[apparentTemperatureMetric],
                observedAtUtc,
                meterology.ApparentTemperatureC
            );
            AddPoint(
                pointLease.GetBuffer(cloudBaseMetric),
                ref counts[cloudBaseMetric],
                observedAtUtc,
                meterology.CloudBaseEstimateM
            );
            AddPoint(
                pointLease.GetBuffer(condensationRiskMetric),
                ref counts[condensationRiskMetric],
                observedAtUtc,
                meterology.CondensationRiskPercent
            );
            AddPoint(
                pointLease.GetBuffer(speedOfSoundMetric),
                ref counts[speedOfSoundMetric],
                observedAtUtc,
                meterology.SpeedOfSoundMps
            );
            AddPoint(
                pointLease.GetBuffer(seaLevelPressureMetric),
                ref counts[seaLevelPressureMetric],
                observedAtUtc,
                seaLevelPressureHPa
            );
            AddPoint(
                pointLease.GetBuffer(moistStaticEnergyMetric),
                ref counts[moistStaticEnergyMetric],
                observedAtUtc,
                moistStaticEnergyKJKg
            );
            AddPoint(
                pointLease.GetBuffer(radioRefractivityMetric),
                ref counts[radioRefractivityMetric],
                observedAtUtc,
                meterology.RadioRefractivityN
            );
            AddPoint(
                pointLease.GetBuffer(estimatedIaqMetric),
                ref counts[estimatedIaqMetric],
                observedAtUtc,
                meterology.EstimatedIaqIndex
            );
            AddPoint(
                pointLease.GetBuffer(humidityCompensatedGasScoreMetric),
                ref counts[humidityCompensatedGasScoreMetric],
                observedAtUtc,
                meterology.HumidityCompensatedGasScorePercent
            );
            AddPoint(
                pointLease.GetBuffer(gasLoadMetric),
                ref counts[gasLoadMetric],
                observedAtUtc,
                meterology.GasLoadPercent
            );
            AddPoint(
                pointLease.GetBuffer(estimatedEco2Metric),
                ref counts[estimatedEco2Metric],
                observedAtUtc,
                meterology.EstimatedEco2Ppm
            );
            AddPoint(
                pointLease.GetBuffer(estimatedBvocMetric),
                ref counts[estimatedBvocMetric],
                observedAtUtc,
                meterology.EstimatedBvocPpm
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
        new(MeterologyTimeSeriesAnalyzer.AssessAirQuality(CreateObservations(readings)));

    internal static StationSignalAnalysisView[] BuildSignalAnalyses(ProcessedWeatherReading[] readings)
    {
        const int temperatureSignal = 0;
        const int humiditySignal = 1;
        const int pressureSignal = 2;
        const int gasResistanceSignal = 3;
        const int estimatedIaqSignal = 4;
        const int gasLoadSignal = 5;

        using var pointLease = new TimeSeriesPointBufferLease(6, readings.Length);
        Span<int> counts = stackalloc int[6];

        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            DateTimeOffset observedAtUtc = reading.ObservedAtUtc;
            MeterologyState meterology = reading.CalculateMeterology();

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
                meterology.EstimatedIaqIndex
            );
            AddPoint(
                pointLease.GetBuffer(gasLoadSignal),
                ref counts[gasLoadSignal],
                observedAtUtc,
                meterology.GasLoadPercent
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

    internal static StationMetricRelationshipView[] BuildMetricRelationships(ProcessedWeatherReading[] readings)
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

    internal static StationDetectedEventView[] BuildDetectedEvents(ProcessedWeatherReading[] readings)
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

    private static StationMetricSummaryView? CreateMetricSummary(
        string label,
        string unit,
        ReadOnlySpan<TimeSeriesPoint> points,
        double? exceedanceThreshold = null
    )
    {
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
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            if (
                !TryGetRelationshipMetricValue(in reading, leftMetric, out double leftValue)
                || !TryGetRelationshipMetricValue(in reading, rightMetric, out double rightValue)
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

        TimeSeriesCorrelation? correlation = MeterologyTimeSeriesAnalyzer.CalculateCorrelation(
            leftPoints[..pointCount],
            rightPoints[..pointCount]
        );

        return correlation is null ? null : new StationMetricRelationshipView(leftLabel, rightLabel, correlation.Value);
    }

    private static bool TryGetRelationshipMetricValue(
        in ProcessedWeatherReading reading,
        RelationshipMetric metric,
        out double value
    )
    {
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
                MeterologyState meterology = reading.CalculateMeterology();
                if (meterology.AbsoluteHumidityGM3 is double absoluteHumidity)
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

    private static MeterologyObservation[] CreateObservations(ProcessedWeatherReading[] readings)
    {
        var observations = new MeterologyObservation[readings.Length];
        for (int rowIndex = 0; rowIndex < readings.Length; rowIndex++)
        {
            ref readonly ProcessedWeatherReading reading = ref readings[rowIndex];
            observations[rowIndex] = new MeterologyObservation(
                reading.ObservedAtUtc,
                reading.HasTemperature ? reading.TemperatureC : null,
                reading.HasHumidity ? reading.HumidityPercent : null,
                reading.HasPressure ? reading.PressureHPa : null,
                reading.HasGasResistance ? reading.GasResistanceOhms : null,
                reading.CalculateMeterology()
            );
        }

        return observations;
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
}
