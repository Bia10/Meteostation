namespace MeteoStation.Meteorology;

public readonly record struct MeteorologyDetectedEvent(
    MeteorologyEventKind Kind,
    DateTimeOffset ObservedAtUtc,
    string Title,
    string Description
);
