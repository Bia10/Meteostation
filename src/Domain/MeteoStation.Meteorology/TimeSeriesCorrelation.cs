namespace MeteoStation.Meteorology;

public readonly record struct TimeSeriesCorrelation(
    int PairCount,
    double PearsonCorrelation,
    int BestLagSteps,
    double? BestLagHours,
    double BestLagCorrelation,
    double? HysteresisArea
);
