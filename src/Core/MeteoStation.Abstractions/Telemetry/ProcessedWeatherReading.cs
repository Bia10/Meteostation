using MeteoStation.Abstractions.Hardware;
using MeteoStation.Meterology;

namespace MeteoStation.Abstractions.Telemetry;

public readonly record struct ProcessedWeatherReading(
    SensorEndpoint Endpoint,
    DateTimeOffset ObservedAtUtc,
    long SampleIndex,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    double DewPointC,
    double AbsoluteHumidityGM3,
    double GasScorePercent,
    double? PressureTrendHPa1h,
    ReadingFieldFlags Fields,
    ReadingQuality Quality,
    bool IsWarmup,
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

    public MeterologyState Meterology => MeterologyCalculator.Calculate(MeterologyInput);
}
