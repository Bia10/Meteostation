namespace MeteoStation.Meterology;

public readonly record struct TimeSeriesPoint(DateTimeOffset ObservedAtUtc, double Value);
