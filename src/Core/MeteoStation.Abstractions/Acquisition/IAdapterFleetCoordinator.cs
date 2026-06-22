namespace MeteoStation.Abstractions.Acquisition;

public readonly record struct AdapterReconnectStatus(
    string State,
    DateTimeOffset? RequestedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? Message
)
{
    public static AdapterReconnectStatus Idle => new("idle", null, null, null);

    public bool IsPending => State == "pending";
}

public readonly record struct AdapterRuntimeStatus(uint? ActiveI2cFrequencyKHz);

public readonly record struct AdapterHardwareStatus(
    bool IsPresent,
    int DetectedSensorCount,
    string State,
    string? Message
)
{
    public static AdapterHardwareStatus Unknown => new(false, 0, "unknown", null);
}

public interface IAdapterFleetCoordinator
{
    IReadOnlyCollection<string> GetActiveAdapterSerials();

    bool IsAdapterActive(string serial);

    AdapterReconnectStatus GetAdapterReconnectStatus(string serial);

    AdapterRuntimeStatus GetAdapterRuntimeStatus(string serial);

    AdapterHardwareStatus GetAdapterHardwareStatus(string serial);

    bool RequestAdapterReconnect(string serial);
}
