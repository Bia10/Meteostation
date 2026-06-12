namespace MeteoStation.Host.UiModels;

public sealed record AlertListView(DateTimeOffset GeneratedAtUtc, AlertView[] Alerts);
