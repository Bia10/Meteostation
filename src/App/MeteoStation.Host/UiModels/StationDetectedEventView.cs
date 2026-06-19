namespace MeteoStation.Host.UiModels;

public readonly record struct StationDetectedEventView(DateTimeOffset ObservedAtUtc, string Title, string Description);
