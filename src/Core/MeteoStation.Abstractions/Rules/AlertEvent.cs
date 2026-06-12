namespace MeteoStation.Abstractions.Rules;

public readonly record struct AlertEvent(
    long Id,
    string StationId,
    DateTimeOffset ObservedAtUtc,
    AlertSeverity Severity,
    string RuleName,
    string Message,
    double? Value,
    double? Threshold
);
