namespace MeteoStation.Host.UiModels;

public sealed record StatusView(
    DateTimeOffset GeneratedAtUtc,
    string Message,
    StationLatestView[] Stations,
    AdapterStatusView[] Adapters
);
