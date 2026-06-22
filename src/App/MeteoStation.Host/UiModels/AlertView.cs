using MeteoStation.Abstractions.Rules;

namespace MeteoStation.Host.UiModels;

public readonly record struct AlertView(
    long Id,
    string StationId,
    string DisplayName,
    DateTimeOffset ObservedAtUtc,
    AlertSeverity Severity,
    string RuleName,
    string Message
);
