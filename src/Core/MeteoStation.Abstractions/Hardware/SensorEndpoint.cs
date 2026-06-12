namespace MeteoStation.Abstractions.Hardware;

public readonly record struct SensorEndpoint(
    string StationId,
    string Location,
    string AdapterSerial,
    string AdapterName,
    byte I2cAddress,
    SensorKind Kind
);
