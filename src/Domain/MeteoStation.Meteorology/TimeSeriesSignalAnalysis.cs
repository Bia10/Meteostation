namespace MeteoStation.Meteorology;

public readonly record struct TimeSeriesSignalAnalysis(
    int SampleCount,
    double? DominantFrequencyPerHour,
    double? DominantPeriodHours,
    double? DominantPower,
    double? AllanDeviation,
    double? DiurnalAmplitude,
    double? DiurnalPhaseHourUtc,
    double? BaselineDriftPerHour,
    double? LatestAnomalyScore,
    double? HighFrequencyFluctuationRms
);
