namespace MeteoStation.Meteorology;

public readonly record struct TimeSeriesStatistics(
    int Count,
    double DurationHours,
    double Minimum,
    double Maximum,
    double Range,
    double Mean,
    double Median,
    double Percentile10,
    double Percentile25,
    double Percentile75,
    double Percentile90,
    double Variance,
    double StandardDeviation,
    double RootMeanSquare,
    double SlopePerHour,
    double IntegralValueHours,
    double? ExceedanceHours,
    double? Lag1Autocorrelation,
    double? DecorrelationTimeHours,
    int ChangePointCount
);
