namespace MeteoStation.Meterology;

public readonly record struct MeterologyObservation(
    DateTimeOffset ObservedAtUtc,
    double? TemperatureC,
    double? RelativeHumidityPercent,
    double? PressureHPa,
    double? GasResistanceOhms,
    MeterologyState Meterology
);
