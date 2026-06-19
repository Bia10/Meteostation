using MeteoStation.Meterology;

namespace MeteoStation.Abstractions.Telemetry;

public readonly record struct RawBme680Reading(
    DateTimeOffset ObservedAtUtc,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    ReadingFieldFlags Fields,
    double ReadDurationMs
)
{
    public bool HasTemperature => (Fields & ReadingFieldFlags.Temperature) != 0;
    public bool HasHumidity => (Fields & ReadingFieldFlags.Humidity) != 0;
    public bool HasPressure => (Fields & ReadingFieldFlags.Pressure) != 0;
    public bool HasGasResistance => (Fields & ReadingFieldFlags.GasResistance) != 0;

    public MeterologyInput MeterologyInput =>
        new(
            HasTemperature ? TemperatureC : null,
            HasHumidity ? HumidityPercent : null,
            HasPressure ? PressureHPa : null,
            HasGasResistance ? GasResistanceOhms : null
        );
}
