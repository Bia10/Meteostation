namespace MeteoStation.Host.UiModels;

public readonly record struct StationContextMetricsView(
    double? ElevationM,
    double? SeaLevelPressureHPa,
    string? PressureTendencyClass,
    double? PressureAnomalyHPa,
    string? WeatherNowcast,
    double? RelativeVerticalDisplacementM,
    double? VerticalSpeedMps,
    double? MoistStaticEnergyKJKg
);
