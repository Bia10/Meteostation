namespace MeteoStation.Meterology;

public static class MeterologyTimeSeriesAnalyzer
{
    public static TimeSeriesStatistics? CalculateStatistics(
        TimeSeriesPoint[] points,
        double? exceedanceThreshold = null
    ) => CalculateStatistics(points.AsSpan(), exceedanceThreshold);

    public static TimeSeriesStatistics? CalculateStatistics(
        ReadOnlySpan<TimeSeriesPoint> points,
        double? exceedanceThreshold = null
    )
    {
        if (points.Length == 0)
        {
            return null;
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        double[] orderedValues = new double[orderedPoints.Length];
        double sumOfValues = 0.0;
        double sumOfSquares = 0.0;

        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double pointValue = orderedPoints[pointIndex].Value;
            orderedValues[pointIndex] = pointValue;
            sumOfValues += pointValue;
            sumOfSquares += pointValue * pointValue;
        }

        Array.Sort(orderedValues);

        double minimumValue = orderedValues[0];
        double maximumValue = orderedValues[^1];
        double meanValue = sumOfValues / orderedPoints.Length;
        double varianceAccumulator = 0.0;
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double centeredValue = orderedPoints[pointIndex].Value - meanValue;
            varianceAccumulator += centeredValue * centeredValue;
        }

        double variance = orderedPoints.Length > 1 ? varianceAccumulator / orderedPoints.Length : 0.0;
        double standardDeviation = Math.Sqrt(variance);
        double rootMeanSquare = Math.Sqrt(sumOfSquares / orderedPoints.Length);
        double medianValue = CalculatePercentile(orderedValues, 0.5);
        double percentile10 = CalculatePercentile(orderedValues, 0.10);
        double percentile25 = CalculatePercentile(orderedValues, 0.25);
        double percentile75 = CalculatePercentile(orderedValues, 0.75);
        double percentile90 = CalculatePercentile(orderedValues, 0.90);
        double durationHours =
            orderedPoints.Length > 1
                ? (orderedPoints[^1].ObservedAtUtc - orderedPoints[0].ObservedAtUtc).TotalHours
                : 0.0;
        double integralValueHours = 0.0;
        double? exceedanceHours = exceedanceThreshold is null ? null : 0.0;

        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            TimeSeriesPoint previousPoint = orderedPoints[pointIndex - 1];
            TimeSeriesPoint currentPoint = orderedPoints[pointIndex];
            double intervalHours = (currentPoint.ObservedAtUtc - previousPoint.ObservedAtUtc).TotalHours;
            integralValueHours += ((previousPoint.Value + currentPoint.Value) / 2.0) * intervalHours;

            if (exceedanceThreshold is double thresholdValue)
            {
                exceedanceHours += CalculateExceedanceHours(previousPoint, currentPoint, thresholdValue);
            }
        }

        double slopePerHour = CalculateSlopePerHour(orderedPoints);
        double? lag1Autocorrelation = CalculateAutocorrelation(orderedPoints, 1);
        double? decorrelationTimeHours = CalculateDecorrelationTimeHours(orderedPoints);
        int changePointCount = CountChangePointsFromOrderedPoints(orderedPoints);

        return new TimeSeriesStatistics(
            orderedPoints.Length,
            durationHours,
            minimumValue,
            maximumValue,
            maximumValue - minimumValue,
            meanValue,
            medianValue,
            percentile10,
            percentile25,
            percentile75,
            percentile90,
            variance,
            standardDeviation,
            rootMeanSquare,
            slopePerHour,
            integralValueHours,
            exceedanceHours,
            lag1Autocorrelation,
            decorrelationTimeHours,
            changePointCount
        );
    }

    public static TimeSeriesPoint[] CalculateRollingAverage(TimeSeriesPoint[] points, int windowSize)
    {
        if (points.Length == 0 || windowSize <= 0)
        {
            return [];
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        var rollingAveragePoints = new TimeSeriesPoint[orderedPoints.Length];
        double runningSum = 0.0;

        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            runningSum += orderedPoints[pointIndex].Value;
            if (pointIndex >= windowSize)
            {
                runningSum -= orderedPoints[pointIndex - windowSize].Value;
            }

            int currentWindowSize = Math.Min(pointIndex + 1, windowSize);
            rollingAveragePoints[pointIndex] = new TimeSeriesPoint(
                orderedPoints[pointIndex].ObservedAtUtc,
                runningSum / currentWindowSize
            );
        }

        return rollingAveragePoints;
    }

    public static TimeSeriesPoint[] CalculateExponentialMovingAverage(TimeSeriesPoint[] points, double smoothingFactor)
    {
        if (points.Length == 0)
        {
            return [];
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        double clampedSmoothingFactor = Math.Clamp(smoothingFactor, double.Epsilon, 1.0);
        var exponentialMovingAveragePoints = new TimeSeriesPoint[orderedPoints.Length];
        double exponentialMovingAverage = orderedPoints[0].Value;
        exponentialMovingAveragePoints[0] = new TimeSeriesPoint(
            orderedPoints[0].ObservedAtUtc,
            exponentialMovingAverage
        );

        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            exponentialMovingAverage =
                (clampedSmoothingFactor * orderedPoints[pointIndex].Value)
                + ((1.0 - clampedSmoothingFactor) * exponentialMovingAverage);
            exponentialMovingAveragePoints[pointIndex] = new TimeSeriesPoint(
                orderedPoints[pointIndex].ObservedAtUtc,
                exponentialMovingAverage
            );
        }

        return exponentialMovingAveragePoints;
    }

    public static TimeSeriesPoint[] CalculateRollingMinimum(TimeSeriesPoint[] points, int windowSize)
    {
        if (points.Length == 0 || windowSize <= 0)
        {
            return [];
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        var rollingMinimumPoints = new TimeSeriesPoint[orderedPoints.Length];
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double rollingMinimum = double.MaxValue;
            int windowStartIndex = Math.Max(0, pointIndex - windowSize + 1);
            for (int windowIndex = windowStartIndex; windowIndex <= pointIndex; windowIndex++)
            {
                rollingMinimum = Math.Min(rollingMinimum, orderedPoints[windowIndex].Value);
            }

            rollingMinimumPoints[pointIndex] = new TimeSeriesPoint(
                orderedPoints[pointIndex].ObservedAtUtc,
                rollingMinimum
            );
        }

        return rollingMinimumPoints;
    }

    public static TimeSeriesPoint[] CalculateRollingMaximum(TimeSeriesPoint[] points, int windowSize)
    {
        if (points.Length == 0 || windowSize <= 0)
        {
            return [];
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        var rollingMaximumPoints = new TimeSeriesPoint[orderedPoints.Length];
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double rollingMaximum = double.MinValue;
            int windowStartIndex = Math.Max(0, pointIndex - windowSize + 1);
            for (int windowIndex = windowStartIndex; windowIndex <= pointIndex; windowIndex++)
            {
                rollingMaximum = Math.Max(rollingMaximum, orderedPoints[windowIndex].Value);
            }

            rollingMaximumPoints[pointIndex] = new TimeSeriesPoint(
                orderedPoints[pointIndex].ObservedAtUtc,
                rollingMaximum
            );
        }

        return rollingMaximumPoints;
    }

    public static TimeSeriesCorrelation? CalculateCorrelation(
        TimeSeriesPoint[] leftPoints,
        TimeSeriesPoint[] rightPoints,
        int maxLagSteps = MeterologyConstants.CrossCorrelationMaximumLagSteps
    ) => CalculateCorrelation(leftPoints.AsSpan(), rightPoints.AsSpan(), maxLagSteps);

    public static TimeSeriesCorrelation? CalculateCorrelation(
        ReadOnlySpan<TimeSeriesPoint> leftPoints,
        ReadOnlySpan<TimeSeriesPoint> rightPoints,
        int maxLagSteps = MeterologyConstants.CrossCorrelationMaximumLagSteps
    )
    {
        double[] leftValues;
        double[] rightValues;
        double averageIntervalHours;
        int pairCount = AlignCommonSamples(
            leftPoints,
            rightPoints,
            out leftValues,
            out rightValues,
            out averageIntervalHours
        );

        if (pairCount < 2)
        {
            return null;
        }

        double? pearsonCorrelation = CalculatePearsonCorrelation(leftValues, rightValues, 0);
        if (pearsonCorrelation is null)
        {
            return null;
        }

        int bestLagSteps = 0;
        double bestLagCorrelation = pearsonCorrelation.Value;
        double strongestAbsoluteCorrelation = Math.Abs(bestLagCorrelation);

        for (int lagSteps = -Math.Abs(maxLagSteps); lagSteps <= Math.Abs(maxLagSteps); lagSteps++)
        {
            if (lagSteps == 0)
            {
                continue;
            }

            if (CalculatePairCountForLag(leftValues.Length, rightValues.Length, lagSteps) < 3)
            {
                continue;
            }

            double? laggedCorrelation = CalculatePearsonCorrelation(leftValues, rightValues, lagSteps);
            if (laggedCorrelation is null)
            {
                continue;
            }

            double absoluteLaggedCorrelation = Math.Abs(laggedCorrelation.Value);
            if (absoluteLaggedCorrelation <= strongestAbsoluteCorrelation)
            {
                continue;
            }

            strongestAbsoluteCorrelation = absoluteLaggedCorrelation;
            bestLagSteps = lagSteps;
            bestLagCorrelation = laggedCorrelation.Value;
        }

        return new TimeSeriesCorrelation(
            pairCount,
            pearsonCorrelation.Value,
            bestLagSteps,
            averageIntervalHours <= 0.0 ? null : averageIntervalHours * bestLagSteps,
            bestLagCorrelation,
            CalculateHysteresisArea(leftValues, rightValues)
        );
    }

    public static TimeSeriesChangePoint[] DetectChangePoints(
        TimeSeriesPoint[] points,
        double sigmaThreshold = MeterologyConstants.TimeSeriesChangePointSigmaThreshold
    )
    {
        if (points.Length < 2)
        {
            return [];
        }

        return DetectChangePointsFromOrderedPoints(OrderPoints(points), sigmaThreshold);
    }

    public static SpectralComponent[] CalculatePowerSpectralDensity(TimeSeriesPoint[] points)
    {
        if (points.Length < 4)
        {
            return [];
        }

        return CalculatePowerSpectralDensityFromOrderedPoints(OrderPoints(points));
    }

    private static SpectralComponent[] CalculatePowerSpectralDensityFromOrderedPoints(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 4)
        {
            return [];
        }

        double averageIntervalHours = CalculateAverageIntervalHours(orderedPoints);
        if (averageIntervalHours <= 0.0)
        {
            return [];
        }

        int pointCount = orderedPoints.Length;
        double[] centeredValues = new double[pointCount];
        double sumOfValues = 0.0;
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            sumOfValues += orderedPoints[pointIndex].Value;
        }

        double meanValue = sumOfValues / pointCount;
        for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
        {
            centeredValues[pointIndex] = orderedPoints[pointIndex].Value - meanValue;
        }

        int maximumComponentIndex = pointCount / 2;
        var spectralComponents = new SpectralComponent[maximumComponentIndex];
        for (int componentIndex = 1; componentIndex <= maximumComponentIndex; componentIndex++)
        {
            double realAccumulator = 0.0;
            double imaginaryAccumulator = 0.0;
            for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
            {
                double angularComponent = (2.0 * Math.PI * componentIndex * pointIndex) / pointCount;
                realAccumulator += centeredValues[pointIndex] * Math.Cos(angularComponent);
                imaginaryAccumulator -= centeredValues[pointIndex] * Math.Sin(angularComponent);
            }

            double power = (realAccumulator * realAccumulator) + (imaginaryAccumulator * imaginaryAccumulator);
            double frequencyPerHour = componentIndex / (pointCount * averageIntervalHours);
            spectralComponents[componentIndex - 1] = new SpectralComponent(
                frequencyPerHour,
                1.0 / frequencyPerHour,
                power / pointCount
            );
        }

        return spectralComponents;
    }

    public static AllanDeviationPoint[] CalculateAllanDeviationProfile(TimeSeriesPoint[] points)
    {
        if (points.Length < 3)
        {
            return [];
        }

        return CalculateAllanDeviationProfileFromOrderedPoints(OrderPoints(points));
    }

    private static AllanDeviationPoint[] CalculateAllanDeviationProfileFromOrderedPoints(
        TimeSeriesPoint[] orderedPoints
    )
    {
        if (orderedPoints.Length < 3)
        {
            return [];
        }

        double averageIntervalHours = CalculateAverageIntervalHours(orderedPoints);
        if (averageIntervalHours <= 0.0)
        {
            return [];
        }

        var allanDeviationPoints = new List<AllanDeviationPoint>();
        for (int clusterSize = 1; clusterSize * 2 <= orderedPoints.Length; clusterSize *= 2)
        {
            int differenceCount = orderedPoints.Length - clusterSize;
            if (differenceCount < 1)
            {
                continue;
            }

            double squaredDifferenceSum = 0.0;
            for (int pointIndex = 0; pointIndex < differenceCount; pointIndex++)
            {
                double meanDifference =
                    (orderedPoints[pointIndex + clusterSize].Value - orderedPoints[pointIndex].Value) / clusterSize;
                squaredDifferenceSum += meanDifference * meanDifference;
            }

            double allanDeviation = Math.Sqrt(squaredDifferenceSum / (2.0 * differenceCount));
            allanDeviationPoints.Add(new AllanDeviationPoint(clusterSize * averageIntervalHours, allanDeviation));
        }

        return allanDeviationPoints.Count == 0 ? [] : [.. allanDeviationPoints];
    }

    public static TimeSeriesSignalAnalysis? AnalyzeSignal(TimeSeriesPoint[] points) => AnalyzeSignal(points.AsSpan());

    public static TimeSeriesSignalAnalysis? AnalyzeSignal(ReadOnlySpan<TimeSeriesPoint> points)
    {
        if (points.Length < 3)
        {
            return null;
        }

        TimeSeriesPoint[] orderedPoints = OrderPoints(points);
        SpectralComponent[] powerSpectralDensity = CalculatePowerSpectralDensityFromOrderedPoints(orderedPoints);
        AllanDeviationPoint[] allanDeviationProfile = CalculateAllanDeviationProfileFromOrderedPoints(orderedPoints);
        SpectralComponent? dominantComponent = null;
        for (int componentIndex = 0; componentIndex < powerSpectralDensity.Length; componentIndex++)
        {
            if (dominantComponent is null || powerSpectralDensity[componentIndex].Power > dominantComponent.Value.Power)
            {
                dominantComponent = powerSpectralDensity[componentIndex];
            }
        }

        var diurnalCycle = CalculateDiurnalCycle(orderedPoints);

        return new TimeSeriesSignalAnalysis(
            orderedPoints.Length,
            dominantComponent?.FrequencyPerHour,
            dominantComponent?.PeriodHours,
            dominantComponent?.Power,
            allanDeviationProfile.Length == 0 ? null : allanDeviationProfile[0].AllanDeviation,
            diurnalCycle.Amplitude,
            diurnalCycle.PhaseHourUtc,
            CalculateSlopePerHour(orderedPoints),
            CalculateLatestAnomalyScore(orderedPoints),
            CalculateHighFrequencyFluctuationRms(orderedPoints)
        );
    }

    public static MeterologyAirQualityAssessment AssessAirQuality(MeterologyObservation[] observations)
    {
        if (observations.Length == 0)
        {
            return default;
        }

        MeterologyObservation[] orderedObservations = [.. observations];
        Array.Sort(
            orderedObservations,
            static (leftObservation, rightObservation) =>
                leftObservation.ObservedAtUtc.CompareTo(rightObservation.ObservedAtUtc)
        );

        MeterologyObservation latestObservation = orderedObservations[^1];
        double[] gasResistanceValues = new double[orderedObservations.Length];
        int gasResistanceCount = 0;
        double? staticIaqIndex = null;
        double? peakGasLoadPercent = null;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (observation.GasResistanceOhms is double gasResistanceOhms)
            {
                gasResistanceValues[gasResistanceCount] = gasResistanceOhms;
                gasResistanceCount++;
            }

            if (observation.Meterology.EstimatedIaqIndex is double estimatedIaqIndex)
            {
                staticIaqIndex = staticIaqIndex is null
                    ? estimatedIaqIndex
                    : (MeterologyConstants.StaticIaqSmoothingFactor * estimatedIaqIndex)
                        + ((1.0 - MeterologyConstants.StaticIaqSmoothingFactor) * staticIaqIndex.Value);
            }

            if (
                observation.Meterology.GasLoadPercent is double gasLoadPercent
                && (peakGasLoadPercent is null || gasLoadPercent > peakGasLoadPercent.Value)
            )
            {
                peakGasLoadPercent = gasLoadPercent;
            }
        }

        Array.Sort(gasResistanceValues, 0, gasResistanceCount);
        double durationHours =
            orderedObservations.Length > 1
                ? (orderedObservations[^1].ObservedAtUtc - orderedObservations[0].ObservedAtUtc).TotalHours
                : 0.0;
        double? longTermGasBaselineOhms =
            gasResistanceCount == 0
                ? null
                : CalculatePercentile(gasResistanceValues.AsSpan(0, gasResistanceCount), 0.90);
        double? driftCompensatedGasScorePercent =
            latestObservation.GasResistanceOhms is not double latestGasResistanceOhms
            || longTermGasBaselineOhms is not double longTermBaselineOhms
                ? null
                : Math.Clamp(latestGasResistanceOhms / longTermBaselineOhms, 0.0, 1.0)
                    * MeterologyConstants.PercentScale;
        int? iaqAccuracyLevel =
            gasResistanceCount == 0 ? null : CalculateIaqAccuracyLevel(gasResistanceCount, durationHours);
        double? gasStabilizationPercent = driftCompensatedGasScorePercent is not double stabilizedGasScorePercent
            ? null
            : CalculateGasStabilizationPercent(durationHours, stabilizedGasScorePercent);
        double? rollingMinimumGasResistanceOhms = CalculateLatestRollingExtreme(
            orderedObservations,
            static observation => observation.GasResistanceOhms,
            findMaximum: false
        );
        double? rollingMaximumGasResistanceOhms = CalculateLatestRollingExtreme(
            orderedObservations,
            static observation => observation.GasResistanceOhms,
            findMaximum: true
        );
        double? gasRecoveryTimeMinutes = CalculateGasRecoveryTimeMinutes(orderedObservations);
        double? vocExposurePercentHours = CalculateVocExposurePercentHours(orderedObservations);
        List<DateTimeOffset> gasLoadEpisodes = DetectGasLoadEpisodes(orderedObservations);
        double? gasEventFrequencyPerHour = durationHours <= 0.0 ? null : gasLoadEpisodes.Count / durationHours;
        double? meanEventRecurrenceHours = CalculateMeanRecurrenceHours(gasLoadEpisodes);
        double? ventilationDecayRatePerHour = CalculateVentilationDecayRatePerHour(orderedObservations);
        double? occupancyLikelihoodPercent = CalculateOccupancyLikelihoodPercent(orderedObservations);
        double? ventilationEffectivenessPercent = CalculateVentilationEffectivenessPercent(orderedObservations);
        double? stormShiftProbabilityPercent = CalculateStormShiftProbabilityPercent(orderedObservations);
        double? floorChangeLikelihoodPercent = CalculateFloorChangeLikelihoodPercent(orderedObservations);
        double? sensorFoulingRiskPercent = CalculateSensorFoulingRiskPercent(orderedObservations);
        double? enclosureAirflowQualityPercent = sensorFoulingRiskPercent is null
            ? null
            : MeterologyConstants.PercentScale - sensorFoulingRiskPercent.Value;
        double? moldRiskPercent = CalculateMoldRiskPercent(latestObservation);
        double? heatStressRiskPercent = CalculateHeatStressRiskPercent(latestObservation);

        return new MeterologyAirQualityAssessment(
            latestObservation.Meterology.EstimatedIaqIndex,
            staticIaqIndex,
            iaqAccuracyLevel,
            latestObservation.Meterology.EstimatedEco2Ppm,
            latestObservation.Meterology.EstimatedBvocPpm,
            latestObservation.Meterology.HumidityCompensatedGasScorePercent,
            longTermGasBaselineOhms,
            driftCompensatedGasScorePercent,
            gasStabilizationPercent,
            peakGasLoadPercent == 0.0 ? null : peakGasLoadPercent,
            rollingMinimumGasResistanceOhms,
            rollingMaximumGasResistanceOhms,
            gasRecoveryTimeMinutes,
            vocExposurePercentHours,
            gasEventFrequencyPerHour,
            meanEventRecurrenceHours,
            ventilationDecayRatePerHour,
            occupancyLikelihoodPercent,
            ventilationEffectivenessPercent,
            stormShiftProbabilityPercent,
            floorChangeLikelihoodPercent,
            sensorFoulingRiskPercent,
            enclosureAirflowQualityPercent,
            moldRiskPercent,
            heatStressRiskPercent
        );
    }

    public static MeterologyDetectedEvent[] DetectEvents(MeterologyObservation[] observations)
    {
        if (observations.Length < 2)
        {
            return [];
        }

        MeterologyObservation[] orderedObservations = [.. observations];
        Array.Sort(
            orderedObservations,
            static (leftObservation, rightObservation) =>
                leftObservation.ObservedAtUtc.CompareTo(rightObservation.ObservedAtUtc)
        );

        var detectedEvents = new List<MeterologyDetectedEvent>();
        MeterologyObservation latestObservation = orderedObservations[^1];

        DetectHumidityEvents(orderedObservations, latestObservation, detectedEvents);
        DetectPressureEvents(orderedObservations, latestObservation, detectedEvents);
        DetectGasEvents(orderedObservations, latestObservation, detectedEvents);
        DetectRelativeAltitudeShift(orderedObservations, latestObservation, detectedEvents);
        DetectWeatherShift(orderedObservations, latestObservation, detectedEvents);
        DetectHumanPresenceSignal(orderedObservations, latestObservation, detectedEvents);
        DetectCookingOrCleaningSignal(orderedObservations, latestObservation, detectedEvents);
        DetectDoorOrWindowOpening(orderedObservations, latestObservation, detectedEvents);
        DetectHvacCycle(orderedObservations, latestObservation, detectedEvents);
        DetectShowerOrHumidifierSignal(orderedObservations, latestObservation, detectedEvents);
        DetectDehumidifierOrAcSignal(orderedObservations, latestObservation, detectedEvents);
        DetectRainNearbySignal(orderedObservations, latestObservation, detectedEvents);
        DetectSensorEnclosureIssue(orderedObservations, latestObservation, detectedEvents);

        return [.. detectedEvents];
    }

    private static TimeSeriesPoint[] OrderPoints(TimeSeriesPoint[] points) => OrderPoints(points.AsSpan());

    private static TimeSeriesPoint[] OrderPoints(ReadOnlySpan<TimeSeriesPoint> points)
    {
        TimeSeriesPoint[] orderedPoints = points.ToArray();
        Array.Sort(
            orderedPoints,
            static (leftPoint, rightPoint) => leftPoint.ObservedAtUtc.CompareTo(rightPoint.ObservedAtUtc)
        );

        return orderedPoints;
    }

    private static double CalculateExceedanceHours(
        TimeSeriesPoint previousPoint,
        TimeSeriesPoint currentPoint,
        double thresholdValue
    )
    {
        double intervalHours = (currentPoint.ObservedAtUtc - previousPoint.ObservedAtUtc).TotalHours;
        bool previousExceedsThreshold = previousPoint.Value > thresholdValue;
        bool currentExceedsThreshold = currentPoint.Value > thresholdValue;

        if (previousExceedsThreshold && currentExceedsThreshold)
        {
            return intervalHours;
        }

        if (!previousExceedsThreshold && !currentExceedsThreshold)
        {
            return 0.0;
        }

        double valueDelta = currentPoint.Value - previousPoint.Value;
        if (Math.Abs(valueDelta) < double.Epsilon)
        {
            return 0.0;
        }

        double thresholdCrossingFraction = (thresholdValue - previousPoint.Value) / valueDelta;
        double thresholdCrossingHours = intervalHours * thresholdCrossingFraction;

        return previousExceedsThreshold
            ? Math.Clamp(thresholdCrossingHours, 0.0, intervalHours)
            : Math.Clamp(intervalHours - thresholdCrossingHours, 0.0, intervalHours);
    }

    private static double CalculateSlopePerHour(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 2)
        {
            return 0.0;
        }

        DateTimeOffset referenceTime = orderedPoints[0].ObservedAtUtc;
        double sumOfTimeHours = 0.0;
        double sumOfValues = 0.0;
        double sumOfTimeValueProducts = 0.0;
        double sumOfSquaredTimeHours = 0.0;

        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double elapsedHours = (orderedPoints[pointIndex].ObservedAtUtc - referenceTime).TotalHours;
            double pointValue = orderedPoints[pointIndex].Value;
            sumOfTimeHours += elapsedHours;
            sumOfValues += pointValue;
            sumOfTimeValueProducts += elapsedHours * pointValue;
            sumOfSquaredTimeHours += elapsedHours * elapsedHours;
        }

        double pointCount = orderedPoints.Length;
        double numerator = (pointCount * sumOfTimeValueProducts) - (sumOfTimeHours * sumOfValues);
        double denominator = (pointCount * sumOfSquaredTimeHours) - (sumOfTimeHours * sumOfTimeHours);

        return Math.Abs(denominator) < double.Epsilon ? 0.0 : numerator / denominator;
    }

    private static double CalculatePercentile(ReadOnlySpan<double> orderedValues, double percentile)
    {
        if (orderedValues.Length == 1)
        {
            return orderedValues[0];
        }

        double clampedPercentile = Math.Clamp(percentile, 0.0, 1.0);
        double scaledIndex = clampedPercentile * (orderedValues.Length - 1);
        int lowerIndex = (int)Math.Floor(scaledIndex);
        int upperIndex = (int)Math.Ceiling(scaledIndex);
        if (lowerIndex == upperIndex)
        {
            return orderedValues[lowerIndex];
        }

        double interpolationFactor = scaledIndex - lowerIndex;
        return orderedValues[lowerIndex]
            + ((orderedValues[upperIndex] - orderedValues[lowerIndex]) * interpolationFactor);
    }

    private static double? CalculateAutocorrelation(TimeSeriesPoint[] orderedPoints, int lagSteps)
    {
        if (orderedPoints.Length - lagSteps < 2)
        {
            return null;
        }

        double[] orderedValues = new double[orderedPoints.Length];
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            orderedValues[pointIndex] = orderedPoints[pointIndex].Value;
        }

        return CalculatePearsonCorrelation(orderedValues, orderedValues, lagSteps);
    }

    private static double? CalculateDecorrelationTimeHours(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 3)
        {
            return null;
        }

        double totalIntervalHours = 0.0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            totalIntervalHours += (
                orderedPoints[pointIndex].ObservedAtUtc - orderedPoints[pointIndex - 1].ObservedAtUtc
            ).TotalHours;
        }

        double averageIntervalHours = totalIntervalHours / (orderedPoints.Length - 1);
        for (int lagSteps = 1; lagSteps < orderedPoints.Length; lagSteps++)
        {
            double? autocorrelation = CalculateAutocorrelation(orderedPoints, lagSteps);
            if (
                autocorrelation is not null
                && Math.Abs(autocorrelation.Value) <= MeterologyConstants.DecorrelationAutocorrelationThreshold
            )
            {
                return lagSteps * averageIntervalHours;
            }
        }

        return null;
    }

    private static double CalculateAverageIntervalHours(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 2)
        {
            return 0.0;
        }

        double totalIntervalHours = 0.0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            totalIntervalHours += (
                orderedPoints[pointIndex].ObservedAtUtc - orderedPoints[pointIndex - 1].ObservedAtUtc
            ).TotalHours;
        }

        return totalIntervalHours / (orderedPoints.Length - 1);
    }

    private static (double? Amplitude, double? PhaseHourUtc) CalculateDiurnalCycle(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 3)
        {
            return (null, null);
        }

        DateTimeOffset referenceTime = orderedPoints[0].ObservedAtUtc;
        double angularFrequency = (2.0 * Math.PI) / MeterologyConstants.DiurnalCyclePeriodHours;
        double cosineAccumulator = 0.0;
        double sineAccumulator = 0.0;

        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double elapsedHours = (orderedPoints[pointIndex].ObservedAtUtc - referenceTime).TotalHours;
            double angle = angularFrequency * elapsedHours;
            cosineAccumulator += orderedPoints[pointIndex].Value * Math.Cos(angle);
            sineAccumulator += orderedPoints[pointIndex].Value * Math.Sin(angle);
        }

        double amplitude =
            (2.0 / orderedPoints.Length)
            * Math.Sqrt((cosineAccumulator * cosineAccumulator) + (sineAccumulator * sineAccumulator));
        double phaseHourUtc =
            (
                Math.Atan2(sineAccumulator, cosineAccumulator)
                / (2.0 * Math.PI)
                * MeterologyConstants.DiurnalCyclePeriodHours
            ) % MeterologyConstants.DiurnalCyclePeriodHours;
        if (phaseHourUtc < 0.0)
        {
            phaseHourUtc += MeterologyConstants.DiurnalCyclePeriodHours;
        }

        return (amplitude, phaseHourUtc);
    }

    private static TimeSeriesChangePoint[] DetectChangePointsFromOrderedPoints(
        TimeSeriesPoint[] orderedPoints,
        double sigmaThreshold = MeterologyConstants.TimeSeriesChangePointSigmaThreshold
    )
    {
        if (orderedPoints.Length < 2)
        {
            return [];
        }

        double[] deltas = new double[orderedPoints.Length - 1];
        double sumOfDeltas = 0.0;
        for (int deltaIndex = 0; deltaIndex < deltas.Length; deltaIndex++)
        {
            deltas[deltaIndex] = orderedPoints[deltaIndex + 1].Value - orderedPoints[deltaIndex].Value;
            sumOfDeltas += deltas[deltaIndex];
        }

        double meanDelta = sumOfDeltas / deltas.Length;
        double varianceAccumulator = 0.0;
        for (int deltaIndex = 0; deltaIndex < deltas.Length; deltaIndex++)
        {
            double centeredDelta = deltas[deltaIndex] - meanDelta;
            varianceAccumulator += centeredDelta * centeredDelta;
        }

        double deltaStandardDeviation = Math.Sqrt(varianceAccumulator / deltas.Length);
        if (deltaStandardDeviation <= double.Epsilon)
        {
            return [];
        }

        var changePoints = new List<TimeSeriesChangePoint>();
        for (int deltaIndex = 0; deltaIndex < deltas.Length; deltaIndex++)
        {
            double zScore = (deltas[deltaIndex] - meanDelta) / deltaStandardDeviation;
            if (Math.Abs(zScore) < sigmaThreshold)
            {
                continue;
            }

            changePoints.Add(
                new TimeSeriesChangePoint(
                    orderedPoints[deltaIndex + 1].ObservedAtUtc,
                    orderedPoints[deltaIndex].Value,
                    orderedPoints[deltaIndex + 1].Value,
                    deltas[deltaIndex],
                    zScore
                )
            );
        }

        return [.. changePoints];
    }

    private static int CountChangePointsFromOrderedPoints(
        TimeSeriesPoint[] orderedPoints,
        double sigmaThreshold = MeterologyConstants.TimeSeriesChangePointSigmaThreshold
    )
    {
        if (orderedPoints.Length < 2)
        {
            return 0;
        }

        int deltaCount = orderedPoints.Length - 1;
        double sumOfDeltas = 0.0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            sumOfDeltas += orderedPoints[pointIndex].Value - orderedPoints[pointIndex - 1].Value;
        }

        double meanDelta = sumOfDeltas / deltaCount;
        double varianceAccumulator = 0.0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double delta = orderedPoints[pointIndex].Value - orderedPoints[pointIndex - 1].Value;
            double centeredDelta = delta - meanDelta;
            varianceAccumulator += centeredDelta * centeredDelta;
        }

        double deltaStandardDeviation = Math.Sqrt(varianceAccumulator / deltaCount);
        if (deltaStandardDeviation <= double.Epsilon)
        {
            return 0;
        }

        int changePointCount = 0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double delta = orderedPoints[pointIndex].Value - orderedPoints[pointIndex - 1].Value;
            double zScore = (delta - meanDelta) / deltaStandardDeviation;
            if (Math.Abs(zScore) >= sigmaThreshold)
            {
                changePointCount++;
            }
        }

        return changePointCount;
    }

    private static int AlignCommonSamples(
        ReadOnlySpan<TimeSeriesPoint> leftPoints,
        ReadOnlySpan<TimeSeriesPoint> rightPoints,
        out double[] leftValues,
        out double[] rightValues,
        out double averageIntervalHours
    )
    {
        TimeSeriesPoint[] orderedLeftPoints = OrderPoints(leftPoints);
        TimeSeriesPoint[] orderedRightPoints = OrderPoints(rightPoints);
        var rightLookup = new Dictionary<DateTimeOffset, double>(orderedRightPoints.Length);
        for (int pointIndex = 0; pointIndex < orderedRightPoints.Length; pointIndex++)
        {
            rightLookup[orderedRightPoints[pointIndex].ObservedAtUtc] = orderedRightPoints[pointIndex].Value;
        }

        var alignedLeftValues = new List<double>(Math.Min(orderedLeftPoints.Length, orderedRightPoints.Length));
        var alignedRightValues = new List<double>(Math.Min(orderedLeftPoints.Length, orderedRightPoints.Length));
        var alignedTimes = new List<DateTimeOffset>(Math.Min(orderedLeftPoints.Length, orderedRightPoints.Length));

        for (int pointIndex = 0; pointIndex < orderedLeftPoints.Length; pointIndex++)
        {
            TimeSeriesPoint leftPoint = orderedLeftPoints[pointIndex];
            if (!rightLookup.TryGetValue(leftPoint.ObservedAtUtc, out double rightValue))
            {
                continue;
            }

            alignedLeftValues.Add(leftPoint.Value);
            alignedRightValues.Add(rightValue);
            alignedTimes.Add(leftPoint.ObservedAtUtc);
        }

        leftValues = [.. alignedLeftValues];
        rightValues = [.. alignedRightValues];
        if (alignedTimes.Count < 2)
        {
            averageIntervalHours = 0.0;
            return alignedTimes.Count;
        }

        double totalIntervalHours = 0.0;
        for (int timeIndex = 1; timeIndex < alignedTimes.Count; timeIndex++)
        {
            totalIntervalHours += (alignedTimes[timeIndex] - alignedTimes[timeIndex - 1]).TotalHours;
        }

        averageIntervalHours = totalIntervalHours / (alignedTimes.Count - 1);
        return alignedTimes.Count;
    }

    private static double? CalculatePearsonCorrelation(double[] leftValues, double[] rightValues, int lagSteps)
    {
        int leftStartIndex = lagSteps < 0 ? -lagSteps : 0;
        int rightStartIndex = lagSteps > 0 ? lagSteps : 0;
        int pairCount = CalculatePairCountForLag(leftValues.Length, rightValues.Length, lagSteps);
        if (pairCount < 2)
        {
            return null;
        }

        double leftMean = 0.0;
        double rightMean = 0.0;
        for (int pairIndex = 0; pairIndex < pairCount; pairIndex++)
        {
            leftMean += leftValues[leftStartIndex + pairIndex];
            rightMean += rightValues[rightStartIndex + pairIndex];
        }

        leftMean /= pairCount;
        rightMean /= pairCount;

        double covariance = 0.0;
        double leftVariance = 0.0;
        double rightVariance = 0.0;
        for (int pairIndex = 0; pairIndex < pairCount; pairIndex++)
        {
            double leftCenteredValue = leftValues[leftStartIndex + pairIndex] - leftMean;
            double rightCenteredValue = rightValues[rightStartIndex + pairIndex] - rightMean;
            covariance += leftCenteredValue * rightCenteredValue;
            leftVariance += leftCenteredValue * leftCenteredValue;
            rightVariance += rightCenteredValue * rightCenteredValue;
        }

        double varianceScale = Math.Sqrt(leftVariance * rightVariance);
        return varianceScale <= double.Epsilon ? null : covariance / varianceScale;
    }

    private static double? CalculateHysteresisArea(double[] leftValues, double[] rightValues)
    {
        if (leftValues.Length < 3 || rightValues.Length < 3 || leftValues.Length != rightValues.Length)
        {
            return null;
        }

        double orientedArea = 0.0;
        for (int pointIndex = 0; pointIndex < leftValues.Length; pointIndex++)
        {
            int nextPointIndex = (pointIndex + 1) % leftValues.Length;
            orientedArea +=
                (leftValues[pointIndex] * rightValues[nextPointIndex])
                - (leftValues[nextPointIndex] * rightValues[pointIndex]);
        }

        return Math.Abs(orientedArea) / 2.0;
    }

    private static double? CalculateLatestAnomalyScore(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 2)
        {
            return null;
        }

        double sum = 0.0;
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            sum += orderedPoints[pointIndex].Value;
        }

        double meanValue = sum / orderedPoints.Length;
        double varianceAccumulator = 0.0;
        for (int pointIndex = 0; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double centeredValue = orderedPoints[pointIndex].Value - meanValue;
            varianceAccumulator += centeredValue * centeredValue;
        }

        double variance = varianceAccumulator / orderedPoints.Length;
        double standardDeviation = Math.Sqrt(variance);
        if (standardDeviation <= double.Epsilon)
        {
            return null;
        }

        return (orderedPoints[^1].Value - meanValue) / standardDeviation;
    }

    private static double? CalculateHighFrequencyFluctuationRms(TimeSeriesPoint[] orderedPoints)
    {
        if (orderedPoints.Length < 2)
        {
            return null;
        }

        double squaredDifferenceSum = 0.0;
        int differenceCount = 0;
        for (int pointIndex = 1; pointIndex < orderedPoints.Length; pointIndex++)
        {
            double difference = orderedPoints[pointIndex].Value - orderedPoints[pointIndex - 1].Value;
            squaredDifferenceSum += difference * difference;
            differenceCount++;
        }

        return differenceCount == 0 ? null : Math.Sqrt(squaredDifferenceSum / differenceCount);
    }

    private static int CalculatePairCountForLag(int leftLength, int rightLength, int lagSteps)
    {
        int leftStartIndex = lagSteps < 0 ? -lagSteps : 0;
        int rightStartIndex = lagSteps > 0 ? lagSteps : 0;
        return Math.Min(leftLength - leftStartIndex, rightLength - rightStartIndex);
    }

    private static double? CalculateLatestRollingExtreme(
        MeterologyObservation[] orderedObservations,
        Func<MeterologyObservation, double?> valueSelector,
        bool findMaximum
    )
    {
        Span<double> latestValues = stackalloc double[3];
        int valueCount = 0;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            if (valueSelector(orderedObservations[observationIndex]) is not double value)
            {
                continue;
            }

            latestValues[valueCount % latestValues.Length] = value;
            valueCount++;
        }

        int latestValueCount = Math.Min(valueCount, latestValues.Length);
        if (latestValueCount == 0)
        {
            return null;
        }

        double result = latestValues[0];
        for (int valueIndex = 1; valueIndex < latestValueCount; valueIndex++)
        {
            result = findMaximum
                ? Math.Max(result, latestValues[valueIndex])
                : Math.Min(result, latestValues[valueIndex]);
        }

        return result;
    }

    private static int CalculateIaqAccuracyLevel(int gasSampleCount, double durationHours)
    {
        if (
            gasSampleCount >= MeterologyConstants.IaqAccuracyMinimumStableSamples
            && durationHours >= MeterologyConstants.IaqAccuracyMinimumStableHours
        )
        {
            return 3;
        }

        if (
            gasSampleCount >= MeterologyConstants.IaqAccuracyMinimumWarmupSamples
            && durationHours >= MeterologyConstants.IaqAccuracyMinimumWarmupHours
        )
        {
            return 2;
        }

        return gasSampleCount >= 3 ? 1 : 0;
    }

    private static double CalculateGasStabilizationPercent(double durationHours, double driftCompensatedGasScorePercent)
    {
        double timeCoveragePercent =
            Math.Clamp(durationHours / MeterologyConstants.GasStabilizationTargetHours, 0.0, 1.0)
            * MeterologyConstants.PercentScale;
        double baselineClosenessPercent =
            MeterologyConstants.PercentScale
            - Math.Abs(MeterologyConstants.PercentScale - driftCompensatedGasScorePercent);

        return Math.Clamp((timeCoveragePercent + baselineClosenessPercent) / 2.0, 0.0, 100.0);
    }

    private static double? CalculateOccupancyLikelihoodPercent(MeterologyObservation[] orderedObservations)
    {
        MeterologyObservation latestObservation = orderedObservations[^1];
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.Meterology.AbsoluteHumidityGM3 is not double latestAbsoluteHumidityGM3
            || referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is not double referenceAbsoluteHumidityGM3
            || latestObservation.TemperatureC is not double latestTemperatureC
            || referenceObservation.Value.TemperatureC is not double referenceTemperatureC
            || latestObservation.Meterology.GasLoadPercent is not double latestGasLoadPercent
            || referenceObservation.Value.Meterology.GasLoadPercent is not double referenceGasLoadPercent
        )
        {
            return null;
        }

        double humiditySignal = Math.Clamp(
            (latestAbsoluteHumidityGM3 - referenceAbsoluteHumidityGM3)
                / MeterologyConstants.OccupancyHumidityRiseThresholdGM3,
            0.0,
            1.0
        );
        double temperatureSignal = Math.Clamp(
            (latestTemperatureC - referenceTemperatureC) / MeterologyConstants.OccupancyTemperatureRiseThresholdC,
            0.0,
            1.0
        );
        double gasSignal = Math.Clamp(
            (latestGasLoadPercent - referenceGasLoadPercent) / MeterologyConstants.OccupancyGasLoadThresholdPercent,
            0.0,
            1.0
        );

        return Math.Clamp(
            ((0.45 * humiditySignal) + (0.20 * temperatureSignal) + (0.35 * gasSignal)) * 100.0,
            0.0,
            100.0
        );
    }

    private static double? CalculateVentilationEffectivenessPercent(MeterologyObservation[] orderedObservations)
    {
        MeterologyObservation latestObservation = orderedObservations[^1];
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.GasResistanceOhms is not double latestGasResistanceOhms
            || referenceObservation.Value.GasResistanceOhms is not double referenceGasResistanceOhms
            || latestObservation.Meterology.AbsoluteHumidityGM3 is not double latestAbsoluteHumidityGM3
            || referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is not double referenceAbsoluteHumidityGM3
        )
        {
            return null;
        }

        double gasRecoveryPercent =
            ((latestGasResistanceOhms - referenceGasResistanceOhms) / referenceGasResistanceOhms)
            * MeterologyConstants.PercentScale;
        double gasSignal = Math.Clamp(
            gasRecoveryPercent / MeterologyConstants.VentilationRecoveryThresholdPercent,
            0.0,
            1.0
        );
        double humiditySignal = Math.Clamp(
            (referenceAbsoluteHumidityGM3 - latestAbsoluteHumidityGM3)
                / MeterologyConstants.VentilationHumidityDropThresholdGM3,
            0.0,
            1.0
        );

        return Math.Clamp(((0.60 * gasSignal) + (0.40 * humiditySignal)) * 100.0, 0.0, 100.0);
    }

    private static double? CalculateGasRecoveryTimeMinutes(MeterologyObservation[] orderedObservations)
    {
        MeterologyObservation peakGasLoadObservation = default;
        double peakGasLoadPercent = double.MinValue;
        bool foundGasLoad = false;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (
                observation.Meterology.GasLoadPercent is double gasLoadPercent
                && (!foundGasLoad || gasLoadPercent > peakGasLoadPercent)
            )
            {
                peakGasLoadObservation = observation;
                peakGasLoadPercent = gasLoadPercent;
                foundGasLoad = true;
            }
        }

        if (!foundGasLoad)
        {
            return null;
        }

        double recoveryThresholdPercent = peakGasLoadPercent / 2.0;
        bool foundPeak = false;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (!foundPeak)
            {
                if (observation.ObservedAtUtc == peakGasLoadObservation.ObservedAtUtc)
                {
                    foundPeak = true;
                }

                continue;
            }

            if (
                observation.Meterology.GasLoadPercent is not double gasLoadPercent
                || gasLoadPercent > recoveryThresholdPercent
            )
            {
                continue;
            }

            return (observation.ObservedAtUtc - peakGasLoadObservation.ObservedAtUtc).TotalMinutes;
        }

        return null;
    }

    private static double? CalculateVocExposurePercentHours(MeterologyObservation[] orderedObservations)
    {
        TimeSeriesPoint[] gasLoadPoints = CreateTimeSeriesPoints(
            orderedObservations,
            static observation => observation.Meterology.GasLoadPercent
        );
        TimeSeriesStatistics? statistics = CalculateStatistics(gasLoadPoints);
        return statistics?.IntegralValueHours;
    }

    private static List<DateTimeOffset> DetectGasLoadEpisodes(MeterologyObservation[] orderedObservations)
    {
        var gasEventTimes = new List<DateTimeOffset>();
        bool inEpisode = false;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            if (orderedObservations[observationIndex].Meterology.GasLoadPercent is not double gasLoadPercent)
            {
                continue;
            }

            if (gasLoadPercent >= MeterologyConstants.CookingGasLoadThresholdPercent)
            {
                if (!inEpisode)
                {
                    gasEventTimes.Add(orderedObservations[observationIndex].ObservedAtUtc);
                    inEpisode = true;
                }
            }
            else
            {
                inEpisode = false;
            }
        }

        return gasEventTimes;
    }

    private static double? CalculateMeanRecurrenceHours(List<DateTimeOffset> eventTimes)
    {
        if (eventTimes.Count < 2)
        {
            return null;
        }

        double totalRecurrenceHours = 0.0;
        for (int eventIndex = 1; eventIndex < eventTimes.Count; eventIndex++)
        {
            totalRecurrenceHours += (eventTimes[eventIndex] - eventTimes[eventIndex - 1]).TotalHours;
        }

        return totalRecurrenceHours / (eventTimes.Count - 1);
    }

    private static double? CalculateVentilationDecayRatePerHour(MeterologyObservation[] orderedObservations)
    {
        MeterologyObservation latestObservation = orderedObservations[^1];
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || referenceObservation.Value.Meterology.GasLoadPercent is not double referenceGasLoadPercent
            || latestObservation.Meterology.GasLoadPercent is not double latestGasLoadPercent
            || latestGasLoadPercent <= 0.0
            || referenceGasLoadPercent <= latestGasLoadPercent
        )
        {
            return null;
        }

        double elapsedHours = (latestObservation.ObservedAtUtc - referenceObservation.Value.ObservedAtUtc).TotalHours;
        if (elapsedHours <= 0.0)
        {
            return null;
        }

        return Math.Log(referenceGasLoadPercent / latestGasLoadPercent) / elapsedHours;
    }

    private static double? CalculateMoldRiskPercent(MeterologyObservation latestObservation)
    {
        if (
            latestObservation.RelativeHumidityPercent is not double relativeHumidityPercent
            || latestObservation.Meterology.DewPointDepressionC is not double dewPointDepressionC
        )
        {
            return null;
        }

        double humiditySignal = Math.Clamp(
            (relativeHumidityPercent - MeterologyConstants.MoldRiskRelativeHumidityOnsetPercent)
                / (
                    MeterologyConstants.MoldRiskRelativeHumidityFullScalePercent
                    - MeterologyConstants.MoldRiskRelativeHumidityOnsetPercent
                ),
            0.0,
            1.0
        );
        double condensationSignal = Math.Clamp(
            (MeterologyConstants.MoldRiskDewPointDepressionThresholdC - dewPointDepressionC)
                / MeterologyConstants.MoldRiskDewPointDepressionThresholdC,
            0.0,
            1.0
        );

        return Math.Clamp(Math.Max(humiditySignal, condensationSignal) * 100.0, 0.0, 100.0);
    }

    private static double? CalculateHeatStressRiskPercent(MeterologyObservation latestObservation)
    {
        double? stressTemperatureC = latestObservation.Meterology.HeatIndexC;
        if (
            latestObservation.Meterology.HumidexC is double humidexC
            && (stressTemperatureC is null || humidexC > stressTemperatureC.Value)
        )
        {
            stressTemperatureC = humidexC;
        }

        if (
            latestObservation.Meterology.ApparentTemperatureC is double apparentTemperatureC
            && (stressTemperatureC is null || apparentTemperatureC > stressTemperatureC.Value)
        )
        {
            stressTemperatureC = apparentTemperatureC;
        }

        if (stressTemperatureC is null)
        {
            return null;
        }

        return Math.Clamp(
            (stressTemperatureC.Value - MeterologyConstants.HeatStressRiskOnsetC)
                / (MeterologyConstants.HeatStressRiskFullScaleC - MeterologyConstants.HeatStressRiskOnsetC)
                * MeterologyConstants.PercentScale,
            0.0,
            100.0
        );
    }

    private static double? CalculateStormShiftProbabilityPercent(MeterologyObservation[] orderedObservations)
    {
        MeterologyObservation latestObservation = orderedObservations[^1];
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.LongEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.PressureHPa is not double latestPressureHPa
            || latestObservation.TemperatureC is not double latestTemperatureC
            || latestObservation.Meterology.ActualVaporPressureHPa is not double latestActualVaporPressureHPa
            || referenceObservation.Value.PressureHPa is not double referencePressureHPa
            || referenceObservation.Value.TemperatureC is not double referenceTemperatureC
            || referenceObservation.Value.Meterology.ActualVaporPressureHPa
                is not double referenceActualVaporPressureHPa
        )
        {
            return null;
        }

        double elapsedHours = (latestObservation.ObservedAtUtc - referenceObservation.Value.ObservedAtUtc).TotalHours;
        if (elapsedHours <= 0.0)
        {
            return null;
        }

        double pressureSignal = Math.Clamp(
            (referencePressureHPa - latestPressureHPa)
                / (MeterologyConstants.RapidPressureChangeThresholdHPaPerHour * elapsedHours),
            0.0,
            1.0
        );
        double temperatureSignal = Math.Clamp(referenceTemperatureC - latestTemperatureC, 0.0, 2.0) / 2.0;
        double moistureSignal =
            Math.Clamp(latestActualVaporPressureHPa - referenceActualVaporPressureHPa, 0.0, 2.0) / 2.0;

        return Math.Clamp(
            ((0.50 * pressureSignal) + (0.20 * temperatureSignal) + (0.30 * moistureSignal)) * 100.0,
            0.0,
            100.0
        );
    }

    private static double? CalculateFloorChangeLikelihoodPercent(MeterologyObservation[] orderedObservations)
    {
        double minimumPressureAltitudeM = double.MaxValue;
        double maximumPressureAltitudeM = double.MinValue;
        bool foundPressureAltitude = false;
        DateTimeOffset latestObservationTime = orderedObservations[^1].ObservedAtUtc;

        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (observation.ObservedAtUtc < latestObservationTime - MeterologyConstants.ShortEventWindow)
            {
                continue;
            }

            if (observation.Meterology.PressureAltitudeM is not double pressureAltitudeM)
            {
                continue;
            }

            minimumPressureAltitudeM = Math.Min(minimumPressureAltitudeM, pressureAltitudeM);
            maximumPressureAltitudeM = Math.Max(maximumPressureAltitudeM, pressureAltitudeM);
            foundPressureAltitude = true;
        }

        if (!foundPressureAltitude)
        {
            return null;
        }

        return Math.Clamp(
            (maximumPressureAltitudeM - minimumPressureAltitudeM)
                / MeterologyConstants.RelativeAltitudeChangeThresholdM
                * 100.0,
            0.0,
            100.0
        );
    }

    private static double? CalculateSensorFoulingRiskPercent(MeterologyObservation[] orderedObservations)
    {
        TimeSeriesPoint[] gasResistancePoints = CreateTimeSeriesPoints(
            orderedObservations,
            static observation => observation.GasResistanceOhms
        );
        TimeSeriesPoint[] humidityPoints = CreateTimeSeriesPoints(
            orderedObservations,
            static observation => observation.RelativeHumidityPercent
        );
        TimeSeriesStatistics? gasStatistics = CalculateStatistics(gasResistancePoints);
        TimeSeriesStatistics? humidityStatistics = CalculateStatistics(humidityPoints);
        if (gasStatistics is null || humidityStatistics is null || gasStatistics.Value.Mean == 0.0)
        {
            return null;
        }

        double relativeGasVariation = gasStatistics.Value.StandardDeviation / gasStatistics.Value.Mean;
        double humidityActivitySignal = Math.Clamp(humidityStatistics.Value.Range / 15.0, 0.0, 1.0);
        double foulingSignal = Math.Clamp((0.08 - relativeGasVariation) / 0.08, 0.0, 1.0);

        return Math.Clamp(foulingSignal * humidityActivitySignal * 100.0, 0.0, 100.0);
    }

    private static TimeSeriesPoint[] CreateTimeSeriesPoints(
        MeterologyObservation[] orderedObservations,
        Func<MeterologyObservation, double?> valueSelector
    )
    {
        int pointCount = 0;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            if (valueSelector(orderedObservations[observationIndex]) is not null)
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
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (valueSelector(observation) is double value)
            {
                points[pointIndex] = new TimeSeriesPoint(observation.ObservedAtUtc, value);
                pointIndex++;
            }
        }

        return points;
    }

    private static void DetectHumidityEvents(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.Meterology.AbsoluteHumidityGM3 is not double latestAbsoluteHumidityGM3
            || referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is not double referenceAbsoluteHumidityGM3
        )
        {
            return;
        }

        double absoluteHumidityDeltaGM3 = latestAbsoluteHumidityGM3 - referenceAbsoluteHumidityGM3;
        if (absoluteHumidityDeltaGM3 >= MeterologyConstants.HumidityRiseEventThresholdGM3)
        {
            detectedEvents.Add(
                new MeterologyDetectedEvent(
                    MeterologyEventKind.RapidHumidityRise,
                    latestObservation.ObservedAtUtc,
                    "Rapid humidity rise",
                    $"Absolute humidity increased by {absoluteHumidityDeltaGM3:0.00} g/m3 over the recent window."
                )
            );
        }
        else if (absoluteHumidityDeltaGM3 <= -MeterologyConstants.DryingEventThresholdGM3)
        {
            detectedEvents.Add(
                new MeterologyDetectedEvent(
                    MeterologyEventKind.RapidDrying,
                    latestObservation.ObservedAtUtc,
                    "Rapid drying",
                    $"Absolute humidity decreased by {Math.Abs(absoluteHumidityDeltaGM3):0.00} g/m3 over the recent window."
                )
            );
        }
    }

    private static void DetectPressureEvents(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.LongEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.PressureHPa is not double latestPressureHPa
            || referenceObservation.Value.PressureHPa is not double referencePressureHPa
        )
        {
            return;
        }

        double elapsedHours = (latestObservation.ObservedAtUtc - referenceObservation.Value.ObservedAtUtc).TotalHours;
        if (elapsedHours <= 0.0)
        {
            return;
        }

        double pressureTrendHPaPerHour = (latestPressureHPa - referencePressureHPa) / elapsedHours;
        if (Math.Abs(pressureTrendHPaPerHour) < MeterologyConstants.RapidPressureChangeThresholdHPaPerHour)
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.RapidPressureChange,
                latestObservation.ObservedAtUtc,
                pressureTrendHPaPerHour < 0.0 ? "Rapid pressure drop" : "Rapid pressure rise",
                $"Pressure changed at {pressureTrendHPaPerHour:0.00} hPa/h over the recent trend window."
            )
        );
    }

    private static void DetectGasEvents(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.GasResistanceOhms is not double latestGasResistanceOhms
            || referenceObservation.Value.GasResistanceOhms is not double referenceGasResistanceOhms
        )
        {
            return;
        }

        double gasResistanceRatio = latestGasResistanceOhms / referenceGasResistanceOhms;
        if (gasResistanceRatio <= MeterologyConstants.GasLoadDropRatioThreshold)
        {
            detectedEvents.Add(
                new MeterologyDetectedEvent(
                    MeterologyEventKind.GasLoadSpike,
                    latestObservation.ObservedAtUtc,
                    "Gas load spike",
                    $"Gas resistance dropped to {gasResistanceRatio:0.00}x of the recent reference level."
                )
            );
        }

        if (
            gasResistanceRatio >= MeterologyConstants.VentilationGasRecoveryRatioThreshold
            && latestObservation.Meterology.AbsoluteHumidityGM3 is double latestAbsoluteHumidityGM3
            && referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is double referenceAbsoluteHumidityGM3
            && latestAbsoluteHumidityGM3
                <= referenceAbsoluteHumidityGM3 - MeterologyConstants.VentilationHumidityDropThresholdGM3
        )
        {
            detectedEvents.Add(
                new MeterologyDetectedEvent(
                    MeterologyEventKind.VentilationPulse,
                    latestObservation.ObservedAtUtc,
                    "Ventilation pulse",
                    $"Gas resistance recovered while absolute humidity fell by {(referenceAbsoluteHumidityGM3 - latestAbsoluteHumidityGM3):0.00} g/m3."
                )
            );
        }
    }

    private static void DetectRelativeAltitudeShift(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        DateTimeOffset observationWindowStart = latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow;
        double minimumPressureAltitudeM = double.MaxValue;
        double maximumPressureAltitudeM = double.MinValue;
        bool foundPressureAltitude = false;

        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (observation.ObservedAtUtc < observationWindowStart)
            {
                continue;
            }

            if (observation.Meterology.PressureAltitudeM is not double pressureAltitudeM)
            {
                continue;
            }

            minimumPressureAltitudeM = Math.Min(minimumPressureAltitudeM, pressureAltitudeM);
            maximumPressureAltitudeM = Math.Max(maximumPressureAltitudeM, pressureAltitudeM);
            foundPressureAltitude = true;
        }

        if (
            !foundPressureAltitude
            || maximumPressureAltitudeM - minimumPressureAltitudeM
                < MeterologyConstants.RelativeAltitudeChangeThresholdM
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.RelativeAltitudeShift,
                latestObservation.ObservedAtUtc,
                "Relative altitude shift",
                $"Pressure altitude moved across {(maximumPressureAltitudeM - minimumPressureAltitudeM):0.00} m within the recent window."
            )
        );
    }

    private static void DetectWeatherShift(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.LongEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.PressureHPa is not double latestPressureHPa
            || latestObservation.TemperatureC is not double latestTemperatureC
            || latestObservation.Meterology.ActualVaporPressureHPa is not double latestActualVaporPressureHPa
            || referenceObservation.Value.PressureHPa is not double referencePressureHPa
            || referenceObservation.Value.TemperatureC is not double referenceTemperatureC
            || referenceObservation.Value.Meterology.ActualVaporPressureHPa
                is not double referenceActualVaporPressureHPa
        )
        {
            return;
        }

        double elapsedHours = (latestObservation.ObservedAtUtc - referenceObservation.Value.ObservedAtUtc).TotalHours;
        if (elapsedHours <= 0.0)
        {
            return;
        }

        double pressureTrendHPaPerHour = (latestPressureHPa - referencePressureHPa) / elapsedHours;
        double temperatureDeltaC = latestTemperatureC - referenceTemperatureC;
        double actualVaporPressureDeltaHPa = latestActualVaporPressureHPa - referenceActualVaporPressureHPa;

        if (
            pressureTrendHPaPerHour <= -MeterologyConstants.RapidPressureChangeThresholdHPaPerHour
            && temperatureDeltaC <= -0.5
            && actualVaporPressureDeltaHPa >= 0.5
        )
        {
            detectedEvents.Add(
                new MeterologyDetectedEvent(
                    MeterologyEventKind.WeatherShift,
                    latestObservation.ObservedAtUtc,
                    "Weather shift signal",
                    $"Pressure fell at {pressureTrendHPaPerHour:0.00} hPa/h while temperature cooled by {Math.Abs(temperatureDeltaC):0.00} C and vapor pressure rose by {actualVaporPressureDeltaHPa:0.00} hPa."
                )
            );
        }
    }

    private static void DetectHumanPresenceSignal(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        double? occupancyLikelihoodPercent = CalculateOccupancyLikelihoodPercent(orderedObservations);
        if (occupancyLikelihoodPercent is not >= 60.0)
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.HumanPresenceSignal,
                latestObservation.ObservedAtUtc,
                "Human presence signal",
                $"Combined temperature, humidity, and gas changes suggest occupancy likelihood near {occupancyLikelihoodPercent:0}%."
            )
        );
    }

    private static void DetectCookingOrCleaningSignal(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.Meterology.GasLoadPercent is not double latestGasLoadPercent
            || latestObservation.TemperatureC is not double latestTemperatureC
            || referenceObservation.Value.TemperatureC is not double referenceTemperatureC
        )
        {
            return;
        }

        if (
            latestGasLoadPercent < MeterologyConstants.CookingGasLoadThresholdPercent
            || latestTemperatureC - referenceTemperatureC < MeterologyConstants.CookingTemperatureRiseThresholdC
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.CookingOrCleaningSignal,
                latestObservation.ObservedAtUtc,
                "Cooking or cleaning signal",
                $"Gas load rose to {latestGasLoadPercent:0.0}% with a temperature increase of {(latestTemperatureC - referenceTemperatureC):0.00} C."
            )
        );
    }

    private static void DetectDoorOrWindowOpening(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.TemperatureC is not double latestTemperatureC
            || referenceObservation.Value.TemperatureC is not double referenceTemperatureC
            || latestObservation.RelativeHumidityPercent is not double latestRelativeHumidityPercent
            || referenceObservation.Value.RelativeHumidityPercent is not double referenceRelativeHumidityPercent
            || latestObservation.PressureHPa is not double latestPressureHPa
            || referenceObservation.Value.PressureHPa is not double referencePressureHPa
        )
        {
            return;
        }

        double temperatureStepC = Math.Abs(latestTemperatureC - referenceTemperatureC);
        double humidityStepPercent = Math.Abs(latestRelativeHumidityPercent - referenceRelativeHumidityPercent);
        double pressureStepHPa = Math.Abs(latestPressureHPa - referencePressureHPa);
        if (
            pressureStepHPa < MeterologyConstants.RapidPressureChangeThresholdHPaPerHour
            || temperatureStepC < MeterologyConstants.DoorWindowTemperatureStepThresholdC
            || humidityStepPercent < MeterologyConstants.DoorWindowHumidityStepThresholdPercent
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.DoorOrWindowOpening,
                latestObservation.ObservedAtUtc,
                "Door or window opening",
                $"Pressure, temperature, and humidity stepped together ({pressureStepHPa:0.00} hPa, {temperatureStepC:0.00} C, {humidityStepPercent:0.0}%)."
            )
        );
    }

    private static void DetectHvacCycle(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        HvacWindowStats stats = CalculateHvacWindowStats(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );

        if (!stats.HasEnoughObservations || !stats.IsCycleCandidate)
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.HvacCycleSignal,
                latestObservation.ObservedAtUtc,
                "HVAC cycle signal",
                $"Recent oscillation suggests HVAC cycling ({stats.TemperatureRangeC:0.00} C and {stats.HumidityRangePercent:0.0}% range)."
            )
        );
    }

    private static HvacWindowStats CalculateHvacWindowStats(
        MeterologyObservation[] orderedObservations,
        DateTimeOffset observationWindowStart
    )
    {
        var stats = new HvacWindowStatsAccumulator();

        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            if (
                TryReadHvacWindowObservation(
                    orderedObservations[observationIndex],
                    observationWindowStart,
                    out double? temperatureOrNull,
                    out double? humidityOrNull
                )
            )
            {
                stats.Add(temperatureOrNull, humidityOrNull);
            }
        }

        return stats.ToStats();
    }

    private static bool TryReadHvacWindowObservation(
        MeterologyObservation observation,
        DateTimeOffset observationWindowStart,
        out double? temperatureOrNull,
        out double? humidityOrNull
    )
    {
        temperatureOrNull = null;
        humidityOrNull = null;
        if (observation.ObservedAtUtc < observationWindowStart)
        {
            return false;
        }

        temperatureOrNull = observation.TemperatureC;
        humidityOrNull = observation.RelativeHumidityPercent;
        return temperatureOrNull is not null || humidityOrNull is not null;
    }

    private struct HvacWindowStatsAccumulator
    {
        private int _recentObservationCount;
        private int _temperatureSignChanges;
        private double? _previousTemperature;
        private double? _previousTemperatureDelta;
        private double _minimumTemperatureC;
        private double _maximumTemperatureC;
        private double _minimumHumidityPercent;
        private double _maximumHumidityPercent;
        private bool _foundTemperature;
        private bool _foundHumidity;

        public HvacWindowStatsAccumulator()
        {
            _minimumTemperatureC = double.MaxValue;
            _maximumTemperatureC = double.MinValue;
            _minimumHumidityPercent = double.MaxValue;
            _maximumHumidityPercent = double.MinValue;
        }

        public void Add(double? temperatureOrNull, double? humidityOrNull)
        {
            _recentObservationCount++;
            if (temperatureOrNull is double temperatureC)
            {
                AddTemperature(temperatureC);
            }

            if (humidityOrNull is double humidityPercent)
            {
                AddHumidity(humidityPercent);
            }

            _previousTemperature = temperatureOrNull;
        }

        public readonly HvacWindowStats ToStats() =>
            new(
                _recentObservationCount,
                _temperatureSignChanges,
                _foundTemperature ? _maximumTemperatureC - _minimumTemperatureC : 0.0,
                _foundHumidity ? _maximumHumidityPercent - _minimumHumidityPercent : 0.0
            );

        private void AddTemperature(double temperatureC)
        {
            _minimumTemperatureC = Math.Min(_minimumTemperatureC, temperatureC);
            _maximumTemperatureC = Math.Max(_maximumTemperatureC, temperatureC);
            _foundTemperature = true;

            if (_previousTemperature is double previousTemperatureValue)
            {
                TrackTemperatureSignChange(temperatureC - previousTemperatureValue);
            }
        }

        private void TrackTemperatureSignChange(double temperatureDelta)
        {
            if (Math.Abs(temperatureDelta) < double.Epsilon)
            {
                return;
            }

            if (
                _previousTemperatureDelta is not null
                && Math.Sign(_previousTemperatureDelta.Value) != Math.Sign(temperatureDelta)
            )
            {
                _temperatureSignChanges++;
            }

            _previousTemperatureDelta = temperatureDelta;
        }

        private void AddHumidity(double humidityPercent)
        {
            _minimumHumidityPercent = Math.Min(_minimumHumidityPercent, humidityPercent);
            _maximumHumidityPercent = Math.Max(_maximumHumidityPercent, humidityPercent);
            _foundHumidity = true;
        }
    }

    private readonly record struct HvacWindowStats(
        int RecentObservationCount,
        int TemperatureSignChanges,
        double TemperatureRangeC,
        double HumidityRangePercent
    )
    {
        public bool HasEnoughObservations => RecentObservationCount >= 4;

        public bool IsCycleCandidate =>
            TemperatureSignChanges >= MeterologyConstants.HvacMinimumOscillationSignChanges
            && TemperatureRangeC >= MeterologyConstants.HvacTemperatureOscillationThresholdC
            && HumidityRangePercent >= MeterologyConstants.HvacHumidityOscillationThresholdPercent;
    }

    private static void DetectShowerOrHumidifierSignal(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.Meterology.AbsoluteHumidityGM3 is not double latestAbsoluteHumidityGM3
            || referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is not double referenceAbsoluteHumidityGM3
            || latestObservation.Meterology.DewPointC is not double latestDewPointC
            || referenceObservation.Value.Meterology.DewPointC is not double referenceDewPointC
        )
        {
            return;
        }

        double absoluteHumidityRiseGM3 = latestAbsoluteHumidityGM3 - referenceAbsoluteHumidityGM3;
        double dewPointRiseC = latestDewPointC - referenceDewPointC;
        if (
            absoluteHumidityRiseGM3 < MeterologyConstants.ShowerHumidityRiseThresholdGM3
            || dewPointRiseC < MeterologyConstants.ShowerDewPointRiseThresholdC
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.ShowerOrHumidifierSignal,
                latestObservation.ObservedAtUtc,
                "Shower or humidifier signal",
                $"Absolute humidity rose by {absoluteHumidityRiseGM3:0.00} g/m3 and dew point rose by {dewPointRiseC:0.00} C."
            )
        );
    }

    private static void DetectDehumidifierOrAcSignal(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.ShortEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.Meterology.AbsoluteHumidityGM3 is not double latestAbsoluteHumidityGM3
            || referenceObservation.Value.Meterology.AbsoluteHumidityGM3 is not double referenceAbsoluteHumidityGM3
            || latestObservation.Meterology.DewPointC is not double latestDewPointC
            || referenceObservation.Value.Meterology.DewPointC is not double referenceDewPointC
        )
        {
            return;
        }

        double absoluteHumidityDropGM3 = referenceAbsoluteHumidityGM3 - latestAbsoluteHumidityGM3;
        double dewPointDropC = referenceDewPointC - latestDewPointC;
        if (
            absoluteHumidityDropGM3 < MeterologyConstants.DryingEventThresholdGM3
            || dewPointDropC < MeterologyConstants.DehumidifierDewPointDropThresholdC
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.DehumidifierOrAcSignal,
                latestObservation.ObservedAtUtc,
                "Dehumidifier or AC signal",
                $"Absolute humidity fell by {absoluteHumidityDropGM3:0.00} g/m3 and dew point fell by {dewPointDropC:0.00} C."
            )
        );
    }

    private static void DetectRainNearbySignal(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        MeterologyObservation? referenceObservation = GetWindowReferenceObservation(
            orderedObservations,
            latestObservation.ObservedAtUtc - MeterologyConstants.LongEventWindow
        );
        if (
            referenceObservation is null
            || latestObservation.PressureHPa is not double latestPressureHPa
            || referenceObservation.Value.PressureHPa is not double referencePressureHPa
            || latestObservation.Meterology.ActualVaporPressureHPa is not double latestActualVaporPressureHPa
            || referenceObservation.Value.Meterology.ActualVaporPressureHPa
                is not double referenceActualVaporPressureHPa
            || latestObservation.Meterology.DewPointDepressionC is not double latestDewPointDepressionC
        )
        {
            return;
        }

        double pressureDropHPa = referencePressureHPa - latestPressureHPa;
        double vaporPressureRiseHPa = latestActualVaporPressureHPa - referenceActualVaporPressureHPa;
        if (
            pressureDropHPa <= 0.0
            || vaporPressureRiseHPa < MeterologyConstants.RainNearbyHumidityRiseThresholdHPa
            || latestDewPointDepressionC > MeterologyConstants.RainNearbyDewPointDepressionThresholdC
        )
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.RainNearbySignal,
                latestObservation.ObservedAtUtc,
                "Rain nearby signal",
                $"Pressure fell by {pressureDropHPa:0.00} hPa while vapor pressure rose by {vaporPressureRiseHPa:0.00} hPa."
            )
        );
    }

    private static void DetectSensorEnclosureIssue(
        MeterologyObservation[] orderedObservations,
        MeterologyObservation latestObservation,
        List<MeterologyDetectedEvent> detectedEvents
    )
    {
        double? sensorFoulingRiskPercent = CalculateSensorFoulingRiskPercent(orderedObservations);
        if (sensorFoulingRiskPercent is not >= MeterologyConstants.SensorEnclosureIssueRiskThresholdPercent)
        {
            return;
        }

        detectedEvents.Add(
            new MeterologyDetectedEvent(
                MeterologyEventKind.SensorEnclosureIssue,
                latestObservation.ObservedAtUtc,
                "Sensor enclosure issue",
                $"Suppressed gas variance suggests enclosure or fouling risk near {sensorFoulingRiskPercent:0.0}%."
            )
        );
    }

    private static int CountSignChanges(
        MeterologyObservation[] observations,
        Func<MeterologyObservation, double?> valueSelector
    )
    {
        int signChangeCount = 0;
        double? previousDelta = null;
        for (int observationIndex = 1; observationIndex < observations.Length; observationIndex++)
        {
            if (
                valueSelector(observations[observationIndex - 1]) is not double previousValue
                || valueSelector(observations[observationIndex]) is not double currentValue
            )
            {
                continue;
            }

            double delta = currentValue - previousValue;
            if (Math.Abs(delta) < double.Epsilon)
            {
                continue;
            }

            if (previousDelta is not null && Math.Sign(previousDelta.Value) != Math.Sign(delta))
            {
                signChangeCount++;
            }

            previousDelta = delta;
        }

        return signChangeCount;
    }

    private static MeterologyObservation? GetWindowReferenceObservation(
        MeterologyObservation[] orderedObservations,
        DateTimeOffset minimumObservationTime
    )
    {
        MeterologyObservation? latestEligibleObservation = null;
        for (int observationIndex = 0; observationIndex < orderedObservations.Length; observationIndex++)
        {
            MeterologyObservation observation = orderedObservations[observationIndex];
            if (observation.ObservedAtUtc < minimumObservationTime)
            {
                continue;
            }

            latestEligibleObservation = observation;
            break;
        }

        return latestEligibleObservation;
    }
}
