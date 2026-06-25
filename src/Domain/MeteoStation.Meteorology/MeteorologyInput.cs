namespace MeteoStation.Meteorology;

public readonly record struct MeteorologyInput(
    double? TemperatureC,
    double? RelativeHumidityPercent,
    double? PressureHPa,
    double? GasResistanceOhms
);
