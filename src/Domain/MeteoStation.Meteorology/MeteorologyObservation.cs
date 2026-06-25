namespace MeteoStation.Meteorology;

public readonly record struct MeteorologyObservation(
    DateTimeOffset ObservedAtUtc,
    double? TemperatureC,
    double? RelativeHumidityPercent,
    double? PressureHPa,
    double? GasResistanceOhms,
    MeteorologyState Meteorology
);
