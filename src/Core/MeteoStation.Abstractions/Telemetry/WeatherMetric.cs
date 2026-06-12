namespace MeteoStation.Abstractions.Telemetry;

public enum WeatherMetric : byte
{
    TemperatureC,
    HumidityPercent,
    PressureHPa,
    GasResistanceOhms,
    DewPointC,
    AbsoluteHumidityGM3,
    GasScorePercent,
}
