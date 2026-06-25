using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Meteorology;

namespace MeteoStation.Host.UiModels;

public readonly record struct StationLatestView(
    string StationId,
    string Location,
    double? ElevationM,
    string AdapterSerial,
    string AdapterName,
    byte I2cAddress,
    DateTimeOffset ObservedAtUtc,
    double TemperatureC,
    double HumidityPercent,
    double PressureHPa,
    double GasResistanceOhms,
    double DewPointC,
    double AbsoluteHumidityGM3,
    double GasScorePercent,
    double? PressureTrendHPa1h,
    MeteorologyState Meteorology,
    ReadingFieldFlags Fields,
    ReadingQuality Quality,
    bool IsWarmup,
    string? LiveStatusLabel,
    string? LiveStatusClass,
    string? LiveStatusReason,
    DateTimeOffset? LiveStatusUpdatedAtUtc,
    int ConsecutiveFailures
);
