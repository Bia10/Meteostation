namespace MeteoStation.Abstractions.Hardware;

public readonly record struct SensorEndpoint(
    string StationId,
    string Location,
    double? ElevationM,
    string AdapterSerial,
    string AdapterName,
    byte I2cAddress,
    SensorKind Kind
);
