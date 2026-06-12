namespace MeteoStation.Abstractions.Status;

public readonly record struct SensorStatus(
    string StationId,
    string AdapterSerial,
    byte I2cAddress,
    DateTimeOffset? LastSeenUtc,
    DateTimeOffset? LastSuccessUtc,
    DateTimeOffset? LastErrorUtc,
    string? LastError,
    int ConsecutiveFailures,
    SensorState State
);
