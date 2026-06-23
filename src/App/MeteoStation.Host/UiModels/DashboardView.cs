namespace MeteoStation.Host.UiModels;

public sealed record DashboardView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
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
    string HardwareState,
    string HardwareLabel,
    string? HardwareMessage,
    string ReconnectState,
    string ReconnectLabel,
    DateTimeOffset? ReconnectRequestedAtUtc,
    DateTimeOffset? ReconnectCompletedAtUtc,
    string? ReconnectMessage,
    uint? I2cFrequencyKHz,
    uint? ActiveI2cFrequencyKHz,
    int? PeriodMs,
    int EffectivePeriodMs,
    DashboardSensorView[] Sensors
)
{
    public int ReportingSensorCount
    {
        get
        {
            int reportingSensorCount = 0;
            for (int sensorIndex = 0; sensorIndex < Sensors.Length; sensorIndex++)
            {
                if (Sensors[sensorIndex].IsReporting)
                {
                    reportingSensorCount++;
                }
            }

            return reportingSensorCount;
        }
    }

    public bool HasReportingSensor => ReportingSensorCount > 0;

    public bool ShowHardwareAlert => HardwareState is "sensor-unavailable" or "probe-failed" && !HasReportingSensor;

    public bool ShowHardwareMessage => ShowHardwareAlert && !string.IsNullOrWhiteSpace(HardwareMessage);

    public bool ShowReconnectBadge => ReconnectState is "pending" or "failed";

    public int WarmupSensorCount
    {
        get
        {
            int warmupSensorCount = 0;
            for (int sensorIndex = 0; sensorIndex < Sensors.Length; sensorIndex++)
            {
                if (Sensors[sensorIndex].StatusClass == "warmup")
                {
                    warmupSensorCount++;
                }
            }

            return warmupSensorCount;
        }
    }

    public int AttentionItemCount
    {
        get
        {
            int attentionItemCount = ShowHardwareAlert ? 1 : 0;
            bool hasSensorAttention = false;
            for (int sensorIndex = 0; sensorIndex < Sensors.Length; sensorIndex++)
            {
                if (IsAttentionStatus(Sensors[sensorIndex].StatusClass))
                {
                    attentionItemCount++;
                    hasSensorAttention = true;
                }
            }

            if (!hasSensorAttention && !ShowHardwareAlert && ReconnectState == "failed")
            {
                attentionItemCount++;
            }

            return attentionItemCount;
        }
    }

    private static bool IsAttentionStatus(string statusClass) =>
        statusClass is "offline" or "missing" or "stale" or "degraded";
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
