using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Meteorology;

public static class MeteorologyReadingExtensions
{
    public static MeteorologyInput ToMeteorologyInput(this in RawBme680Reading reading) =>
        new(
            reading.HasTemperature ? reading.TemperatureC : null,
            reading.HasHumidity ? reading.HumidityPercent : null,
            reading.HasPressure ? reading.PressureHPa : null,
            reading.HasGasResistance ? reading.GasResistanceOhms : null
        );

    public static MeteorologyInput ToMeteorologyInput(this in ProcessedWeatherReading reading) =>
        new(
            reading.HasTemperature ? reading.TemperatureC : null,
            reading.HasHumidity ? reading.HumidityPercent : null,
            reading.HasPressure ? reading.PressureHPa : null,
            reading.HasGasResistance ? reading.GasResistanceOhms : null
        );

    public static MeteorologyState CalculateMeteorology(this in ProcessedWeatherReading reading) =>
        MeteorologyCalculator.Calculate(reading.ToMeteorologyInput());
}
