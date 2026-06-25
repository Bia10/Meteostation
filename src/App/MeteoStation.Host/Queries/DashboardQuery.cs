using System.Globalization;
using System.Runtime.InteropServices;
using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

public static class DashboardQuery
{
    public static async ValueTask<DashboardView> LoadAsync(
        MeteoStationOptions options,
        IReadingStore readings,
        IStatusStore statuses,
        IAdapterFleetCoordinator fleet,
        CancellationToken cancellationToken
    )
    {
        var latest = await readings.GetLatestForAllStationsAsync(cancellationToken);
        var sensorStatuses = await statuses.GetAllAsync(cancellationToken);
        var generatedAtUtc = DateTimeOffset.UtcNow;
        var configuredStationIds = GetConfiguredStationIds(options);

        List<StationLatestView> stationViewList = new(Math.Min(latest.Length, configuredStationIds.Count));
        var stationIndexesById = new Dictionary<string, int>(
            Math.Min(latest.Length, configuredStationIds.Count),
            StringComparer.OrdinalIgnoreCase
        );
        for (int i = 0; i < latest.Length; i++)
        {
            var stationView = ViewMapping.ToView(in latest[i]);
            if (!configuredStationIds.Contains(stationView.StationId))
            {
                continue;
            }

            stationIndexesById[stationView.StationId] = stationViewList.Count;
            stationViewList.Add(stationView);
        }

        var stationViews = stationViewList.ToArray();

        var statusesById = new Dictionary<string, SensorStatus>(
            sensorStatuses.Length,
            StringComparer.OrdinalIgnoreCase
        );
        for (int i = 0; i < sensorStatuses.Length; i++)
        {
            statusesById[sensorStatuses[i].StationId] = sensorStatuses[i];
        }

        int configuredSensors = 0;
        int activeAdapters = 0;
        int reportingSensors = 0;
        var adapterViews = new DashboardAdapterView[options.Adapters.Length];
        for (int adapterIndex = 0; adapterIndex < options.Adapters.Length; adapterIndex++)
        {
            var adapter = options.Adapters[adapterIndex];
            bool isWorkerActive = fleet.IsAdapterActive(adapter.Serial);
            var hardwareStatus = fleet.GetAdapterHardwareStatus(adapter.Serial);
            var runtimeStatus = fleet.GetAdapterRuntimeStatus(adapter.Serial);
            var reconnectStatus = fleet.GetAdapterReconnectStatus(adapter.Serial);
            bool hasReportingSensor = false;
            int effectivePeriodMs = GetEffectivePeriodMs(options, adapter);

            configuredSensors += adapter.Sensors.Length;
            var sensorViews = new DashboardSensorView[adapter.Sensors.Length];
            TimeSpan freshnessWindow = GetFreshnessWindow(options, effectivePeriodMs);
            for (int sensorIndex = 0; sensorIndex < adapter.Sensors.Length; sensorIndex++)
            {
                var sensor = adapter.Sensors[sensorIndex];
                bool hasLatest = stationIndexesById.TryGetValue(sensor.StationId, out int latestReadingIndex);
                StationLatestView latestReading = hasLatest ? stationViews[latestReadingIndex] : default;
                bool hasStatus = statusesById.TryGetValue(sensor.StationId, out var sensorStatus);
                SensorState sensorState = hasStatus ? sensorStatus.State : SensorState.Unknown;
                bool hasFreshReading = hasLatest && generatedAtUtc - latestReading.ObservedAtUtc <= freshnessWindow;
                string statusClass = ResolveStatusClass(sensorState, hasStatus, hasLatest, hasFreshReading);
                string statusLabel = ResolveStatusLabel(statusClass);
                bool isReporting = IsReportingStatus(statusClass);
                if (isReporting)
                {
                    reportingSensors++;
                    hasReportingSensor = true;
                }

                if (hasLatest)
                {
                    stationViews[latestReadingIndex] = latestReading with
                    {
                        LiveStatusLabel = statusLabel,
                        LiveStatusClass = statusClass,
                        LiveStatusReason = hasStatus ? sensorStatus.LastError : null,
                        LiveStatusUpdatedAtUtc = hasStatus
                            ? sensorStatus.LastErrorUtc ?? sensorStatus.LastSeenUtc ?? sensorStatus.LastSuccessUtc
                            : latestReading.ObservedAtUtc,
                        ConsecutiveFailures = hasStatus ? sensorStatus.ConsecutiveFailures : 0,
                    };
                }

                sensorViews[sensorIndex] = new DashboardSensorView(
                    sensor.StationId,
                    sensor.Location,
                    sensor.Kind,
                    sensor.Address,
                    hasStatus
                        ? MeteoFormatter.FormatI2cAddress(sensorStatus.I2cAddress)
                        : FormatI2cAddress(sensor.Address),
                    adapter.Serial,
                    sensor.ElevationM,
                    isReporting,
                    hasFreshReading,
                    statusLabel,
                    statusClass,
                    hasLatest ? MeteoFormatter.LabelForQuality(latestReading.Quality) : null,
                    hasLatest ? latestReading.ObservedAtUtc : null,
                    hasStatus ? sensorStatus.LastSeenUtc : null,
                    hasStatus ? sensorStatus.LastSuccessUtc
                        : hasLatest ? latestReading.ObservedAtUtc
                        : null,
                    hasStatus ? sensorStatus.LastErrorUtc : null,
                    hasStatus ? sensorStatus.LastError : null,
                    hasStatus ? sensorStatus.ConsecutiveFailures : 0,
                    hasLatest ? latestReading.TemperatureC : null,
                    hasLatest ? latestReading.HumidityPercent : null,
                    hasLatest ? latestReading.PressureHPa : null
                );
            }

            bool isConnected = isWorkerActive || hasReportingSensor || hardwareStatus.IsPresent;
            if (isConnected)
            {
                activeAdapters++;
            }
            var adapterHardware = ResolveHardwareStatus(hardwareStatus, isWorkerActive, adapter.Sensors.Length);
            var adapterReconnect = ResolveReconnectStatus(reconnectStatus, sensorViews, isWorkerActive, generatedAtUtc);

            adapterViews[adapterIndex] = new DashboardAdapterView(
                adapter.Name,
                adapter.Serial,
                "FT232H",
                isConnected,
                adapterHardware.State,
                adapterHardware.Label,
                adapterHardware.Message,
                adapterReconnect.State,
                adapterReconnect.Label,
                adapterReconnect.RequestedAtUtc,
                adapterReconnect.CompletedAtUtc,
                adapterReconnect.Message,
                adapter.I2cFrequencyKHz,
                runtimeStatus.ActiveI2cFrequencyKHz,
                adapter.PeriodMs,
                effectivePeriodMs,
                sensorViews
            );
        }

        return new DashboardView(
            generatedAtUtc,
            options.Ui.TextGlowEnabled,
            new DashboardHostView(Environment.MachineName, Environment.ProcessId, RuntimeInformation.OSDescription),
            options.Adapters.Length,
            activeAdapters,
            configuredSensors,
            reportingSensors,
            adapterViews,
            stationViews
        );
    }

    private static HashSet<string> GetConfiguredStationIds(MeteoStationOptions options)
    {
        HashSet<string> stationIds = new(StringComparer.OrdinalIgnoreCase);
        for (int adapterIndex = 0; adapterIndex < options.Adapters.Length; adapterIndex++)
        {
            var sensors = options.Adapters[adapterIndex].Sensors;
            for (int sensorIndex = 0; sensorIndex < sensors.Length; sensorIndex++)
            {
                if (!string.IsNullOrWhiteSpace(sensors[sensorIndex].StationId))
                {
                    stationIds.Add(sensors[sensorIndex].StationId);
                }
            }
        }

        return stationIds;
    }

    private static (string State, string Label, string? Message) ResolveHardwareStatus(
        AdapterHardwareStatus status,
        bool isWorkerActive,
        int configuredSensorCount
    )
    {
        if (status.State == "sensor-unavailable")
        {
            return (
                "sensor-unavailable",
                "BME680 unavailable",
                status.Message
                    ?? $"Adapter is connected, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}."
            );
        }

        if (status.State == "probe-failed")
        {
            return (
                "probe-failed",
                "Probe failed",
                status.Message ?? "Adapter was detected, but the hardware probe did not complete."
            );
        }

        if (status.IsPresent || isWorkerActive)
        {
            return ("available", configuredSensorCount == 0 ? "Adapter detected" : "BME680 detected", null);
        }

        return ("unknown", "Unknown", null);
    }

    private static int GetEffectivePeriodMs(MeteoStationOptions options, AdapterOptions adapter) =>
        Math.Max(1, adapter.PeriodMs ?? options.Acquisition.DefaultPeriodMs);

    private static TimeSpan GetFreshnessWindow(MeteoStationOptions options, int periodMs)
    {
        int multiplier = Math.Max(1, options.Rules.OfflineMultiplier);
        int windowMs = Math.Max(10_000, periodMs * multiplier);
        return TimeSpan.FromMilliseconds(windowMs);
    }

    private static string ResolveStatusClass(SensorState state, bool hasStatus, bool hasLatest, bool hasFreshReading)
    {
        if (hasStatus && state is SensorState.Missing)
        {
            return "missing";
        }

        if (hasStatus && state is SensorState.Offline)
        {
            return "offline";
        }

        if (!hasLatest)
        {
            return hasStatus ? StateToClass(state) : "missing";
        }

        if (!hasFreshReading)
        {
            return "stale";
        }

        return StateToClass(state);
    }

    private static string StateToClass(SensorState state) =>
        state switch
        {
            SensorState.Warmup => "warmup",
            SensorState.Degraded => "degraded",
            SensorState.Offline => "offline",
            SensorState.Missing => "missing",
            SensorState.Healthy or SensorState.Unknown => "reporting",
            _ => "missing",
        };

    private static bool IsReportingStatus(string statusClass) => statusClass is "reporting" or "warmup" or "degraded";

    private static string ResolveStatusLabel(string statusClass) =>
        statusClass switch
        {
            "reporting" => "healthy",
            "warmup" => "warmup",
            "degraded" => "degraded",
            "offline" => "offline",
            "stale" => "stale",
            _ => "missing",
        };

    private static string ResolveReconnectLabel(string state) =>
        state switch
        {
            "pending" => "reconnecting",
            "succeeded" => "reconnected",
            "failed" => "reconnect failed",
            _ => string.Empty,
        };

    private static (
        string State,
        string Label,
        DateTimeOffset? RequestedAtUtc,
        DateTimeOffset? CompletedAtUtc,
        string? Message
    ) ResolveReconnectStatus(
        AdapterReconnectStatus status,
        DashboardSensorView[] sensors,
        bool isWorkerActive,
        DateTimeOffset generatedAtUtc
    )
    {
        if (status.State == "idle")
        {
            return ("idle", string.Empty, null, null, null);
        }

        bool hasReportingSensor = HasReconnectSuccess(sensors, status.RequestedAtUtc);
        if (status.State != "idle" && hasReportingSensor)
        {
            return (
                "succeeded",
                "recovered",
                status.RequestedAtUtc,
                LatestSuccessUtc(sensors, status.RequestedAtUtc) ?? status.CompletedAtUtc ?? generatedAtUtc,
                "At least one configured sensor is reporting."
            );
        }

        if (status.State != "idle" && TryGetReconnectProblem(sensors, status.RequestedAtUtc, out var problem))
        {
            return (
                "failed",
                "recovery failed",
                status.RequestedAtUtc,
                problem.LastErrorUtc ?? problem.LastSeenUtc ?? status.CompletedAtUtc ?? generatedAtUtc,
                string.IsNullOrWhiteSpace(problem.LastError)
                    ? "Configured sensor is not reporting after adapter restart."
                    : problem.LastError
            );
        }

        if (status.State == "pending" && sensors.Length == 0 && isWorkerActive)
        {
            return (
                "succeeded",
                "worker running",
                status.RequestedAtUtc,
                status.CompletedAtUtc ?? generatedAtUtc,
                "Adapter worker is running; no sensors are configured."
            );
        }

        if (status.State == "pending" && isWorkerActive)
        {
            return (
                "pending",
                "waiting for sensor",
                status.RequestedAtUtc,
                null,
                status.Message ?? "Adapter worker is running; waiting for configured sensor sample."
            );
        }

        return (
            status.State,
            ResolveReconnectLabel(status.State),
            status.RequestedAtUtc,
            status.CompletedAtUtc,
            status.Message
        );
    }

    private static bool HasReconnectSuccess(DashboardSensorView[] sensors, DateTimeOffset? requestedAtUtc)
    {
        for (int i = 0; i < sensors.Length; i++)
        {
            DateTimeOffset? successAtUtc = sensors[i].LastSuccessUtc ?? sensors[i].LastObservedAtUtc;
            if (
                sensors[i].IsReporting
                && sensors[i].HasFreshReading
                && IsAtOrAfterRequest(successAtUtc, requestedAtUtc)
            )
            {
                return true;
            }
        }

        return false;
    }

    private static DateTimeOffset? LatestSuccessUtc(DashboardSensorView[] sensors, DateTimeOffset? requestedAtUtc)
    {
        DateTimeOffset? latest = null;
        for (int i = 0; i < sensors.Length; i++)
        {
            DateTimeOffset? successAtUtc = sensors[i].LastSuccessUtc ?? sensors[i].LastObservedAtUtc;
            if (
                sensors[i].IsReporting
                && successAtUtc is DateTimeOffset success
                && IsAtOrAfterRequest(success, requestedAtUtc)
                && (latest is null || success > latest)
            )
            {
                latest = success;
            }
        }

        return latest;
    }

    private static bool TryGetReconnectProblem(
        DashboardSensorView[] sensors,
        DateTimeOffset? requestedAtUtc,
        out DashboardSensorView problem
    )
    {
        for (int i = 0; i < sensors.Length; i++)
        {
            DateTimeOffset? problemAtUtc = sensors[i].LastErrorUtc ?? sensors[i].LastSeenUtc;
            if (
                sensors[i].StatusClass is "offline" or "missing" or "stale"
                && IsAtOrAfterRequest(problemAtUtc, requestedAtUtc)
            )
            {
                problem = sensors[i];
                return true;
            }
        }

        problem = default;
        return false;
    }

    private static bool IsAtOrAfterRequest(DateTimeOffset? observedAtUtc, DateTimeOffset? requestedAtUtc) =>
        requestedAtUtc is null || (observedAtUtc is DateTimeOffset observedAt && observedAt >= requestedAtUtc);

    private static string FormatI2cAddress(string address) =>
        TryParseI2cAddress(address, out byte parsedAddress) ? MeteoFormatter.FormatI2cAddress(parsedAddress) : address;

    private static bool TryParseI2cAddress(string address, out byte parsedAddress)
    {
        string trimmed = address.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return byte.TryParse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedAddress);
        }

        return byte.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedAddress);
    }
}
