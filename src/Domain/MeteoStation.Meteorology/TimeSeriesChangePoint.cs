namespace MeteoStation.Meteorology;

public readonly record struct TimeSeriesChangePoint(
    DateTimeOffset ObservedAtUtc,
    double PreviousValue,
    double CurrentValue,
    double Delta,
    double ZScore
);
