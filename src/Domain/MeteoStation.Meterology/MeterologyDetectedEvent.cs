namespace MeteoStation.Meterology;

public readonly record struct MeterologyDetectedEvent(
    MeterologyEventKind Kind,
    DateTimeOffset ObservedAtUtc,
    string Title,
    string Description
);
