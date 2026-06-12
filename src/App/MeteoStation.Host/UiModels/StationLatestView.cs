using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationLatestView(
    string StationId,
    string Location,
    string AdapterSerial,
    byte I2cAddress,
    DateTimeOffset ObservedAtUtc,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    double DewPointC,
    double AbsoluteHumidityGM3,
    double GasScorePercent,
    ReadingFieldFlags Fields,
    ReadingQuality Quality,
    bool IsWarmup
);
