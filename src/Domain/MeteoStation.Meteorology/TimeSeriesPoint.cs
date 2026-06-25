namespace MeteoStation.Meteorology;

public readonly record struct TimeSeriesPoint(DateTimeOffset ObservedAtUtc, double Value);
