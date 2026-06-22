namespace MeteoStation.Host.UiModels;

public sealed record StatusView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string Message,
    DashboardSensorView[] Sensors,
    AdapterStatusView[] Adapters
);
