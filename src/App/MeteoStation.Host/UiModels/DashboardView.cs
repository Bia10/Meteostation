using System.Linq;

namespace MeteoStation.Host.UiModels;

public sealed record DashboardView(
    DateTimeOffset GeneratedAtUtc,
    DashboardHostView Host,
    int AdapterCount,
    int ActiveAdapterCount,
    int ConfiguredSensorCount,
    int HealthySensorCount,
    DashboardAdapterView[] Adapters,
    StationLatestView[] Stations
);

public readonly record struct DashboardHostView(string MachineName, int ProcessId, string OperatingSystem);

public readonly record struct DashboardAdapterView(
    string Name,
    string Serial,
    string ConnectorKind,
    bool IsConnected,
    string ReconnectState,
    string ReconnectLabel,
    DateTimeOffset? ReconnectRequestedAtUtc,
    DateTimeOffset? ReconnectCompletedAtUtc,
    string? ReconnectMessage,
    uint? I2cFrequencyKHz,
    uint? ActiveI2cFrequencyKHz,
    int? PeriodMs,
    DashboardSensorView[] Sensors
)
{
    public int ReportingSensorCount => Sensors.Count(static sensor => sensor.IsReporting);
}

public readonly record struct DashboardSensorView(
    string StationId,
    string Location,
    string Kind,
    string Address,
    string I2cAddressLabel,
    string AdapterSerial,
    double? ElevationM,
    bool IsReporting,
    bool HasFreshReading,
    string StatusLabel,
    string StatusClass,
    string? Quality,
    DateTimeOffset? LastObservedAtUtc,
    DateTimeOffset? LastSeenUtc,
    DateTimeOffset? LastSuccessUtc,
    DateTimeOffset? LastErrorUtc,
    string? LastError,
    int ConsecutiveFailures,
    double? TemperatureC,
    double? HumidityPercent,
    double? PressureHPa
);
