namespace MeteoStation.Host.UiModels;

public sealed record StatusView(
    DateTimeOffset GeneratedAtUtc,
    string Message,
    DashboardSensorView[] Sensors,
    AdapterStatusView[] Adapters
);
