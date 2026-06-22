namespace MeteoStation.Host.UiModels;

public readonly record struct AdapterStatusView(
    string Name,
    string Serial,
    bool IsConnected,
    string HardwareState,
    string HardwareLabel,
    string? HardwareMessage,
    int SensorsCount,
    uint? I2cFrequencyKHz,
    uint? ActiveI2cFrequencyKHz,
    string ReconnectState,
    string ReconnectLabel,
    DateTimeOffset? ReconnectRequestedAtUtc,
    DateTimeOffset? ReconnectCompletedAtUtc,
    string? ReconnectMessage
);
