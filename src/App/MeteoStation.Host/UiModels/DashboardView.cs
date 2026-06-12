namespace MeteoStation.Host.UiModels;

public sealed record DashboardView(
    DateTimeOffset GeneratedAtUtc,
    int AdapterCount,
    int ConfiguredSensorCount,
    int HealthySensorCount,
    StationLatestView[] Stations,
    AlertView[] ActiveAlerts
);
