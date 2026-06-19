using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Meterology;

public static class MeterologyReadingExtensions
{
    public static MeterologyInput ToMeterologyInput(this in RawBme680Reading reading) =>
        new(
            reading.HasTemperature ? reading.TemperatureC : null,
            reading.HasHumidity ? reading.HumidityPercent : null,
            reading.HasPressure ? reading.PressureHPa : null,
            reading.HasGasResistance ? reading.GasResistanceOhms : null
        );

    public static MeterologyInput ToMeterologyInput(this in ProcessedWeatherReading reading) =>
        new(
            reading.HasTemperature ? reading.TemperatureC : null,
            reading.HasHumidity ? reading.HumidityPercent : null,
            reading.HasPressure ? reading.PressureHPa : null,
            reading.HasGasResistance ? reading.GasResistanceOhms : null
        );

    public static MeterologyState CalculateMeterology(this in ProcessedWeatherReading reading) =>
        MeterologyCalculator.Calculate(reading.ToMeterologyInput());
}
