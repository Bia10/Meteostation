namespace MeteoStation.Meterology;

public readonly record struct MeterologyInput(
    double? TemperatureC,
    double? RelativeHumidityPercent,
    double? PressureHPa,
    double? GasResistanceOhms
);
