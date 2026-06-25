namespace MeteoStation.Meteorology;

public readonly record struct MeteorologyAirQualityAssessment(
    double? LatestEstimatedIaqIndex,
    double? StaticIaqIndex,
    int? IaqAccuracyLevel,
    double? LatestEstimatedEco2Ppm,
    double? LatestEstimatedBvocPpm,
    double? HumidityCompensatedGasScorePercent,
    double? LongTermGasBaselineOhms,
    double? DriftCompensatedGasScorePercent,
    double? GasStabilizationPercent,
    double? PeakGasLoadPercent,
    double? RollingMinimumGasResistanceOhms,
    double? RollingMaximumGasResistanceOhms,
    double? GasRecoveryTimeMinutes,
    double? VocExposurePercentHours,
    double? GasEventFrequencyPerHour,
    double? MeanEventRecurrenceHours,
    double? VentilationDecayRatePerHour,
    double? OccupancyLikelihoodPercent,
    double? VentilationEffectivenessPercent,
    double? StormShiftProbabilityPercent,
    double? FloorChangeLikelihoodPercent,
    double? SensorFoulingRiskPercent,
    double? EnclosureAirflowQualityPercent,
    double? MoldRiskPercent,
    double? HeatStressRiskPercent
);
