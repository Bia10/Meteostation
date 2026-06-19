namespace MeteoStation.Abstractions.Status;

public readonly record struct FailureEvent(
    long Id,
    string StationId,
    string AdapterSerial,
    byte I2cAddress,
    DateTimeOffset ObservedAtUtc,
    SensorState State,
    string Category,
    string Message,
    int ConsecutiveFailures,
    DateTimeOffset? LastSuccessUtc
);
