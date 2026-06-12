namespace MeteoStation.Host.UiModels;

public sealed record HistoryView(
    DateTimeOffset GeneratedAtUtc,
    string? StationId,
    string Range,
    StationLatestView[] Readings
);
