using MeteoStation.Abstractions.Storage;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class ExportEndpoints
{
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/api/diagnostics/adapters",
            (MeteoStationOptions options, AdapterFleetService fleet) =>
            {
                var statusViews = new AdapterStatusView[options.Adapters.Length];
                for (int i = 0; i < options.Adapters.Length; i++)
                {
                    var adapter = options.Adapters[i];
                    bool isConnected = fleet.IsAdapterActive(adapter.Serial);
                    var reconnectStatus = fleet.GetAdapterReconnectStatus(adapter.Serial);
                    var runtimeStatus = fleet.GetAdapterRuntimeStatus(adapter.Serial);
                    statusViews[i] = new AdapterStatusView(
                        adapter.Name,
                        adapter.Serial,
                        isConnected,
                        adapter.Sensors.Length,
                        adapter.I2cFrequencyKHz,
                        runtimeStatus.ActiveI2cFrequencyKHz,
                        reconnectStatus.State,
                        ReconnectLabel(reconnectStatus.State),
                        reconnectStatus.RequestedAtUtc,
                        reconnectStatus.CompletedAtUtc,
                        reconnectStatus.Message
                    );
                }
                return Results.Ok(statusViews);
            }
        );

        endpoints.MapGet(
            "/api/diagnostics/stations",
            async (IReadingStore store, CancellationToken ct) =>
            {
                var latest = await store.GetLatestForAllStationsAsync(ct);
                var views = new StationLatestView[latest.Length];
                for (int i = 0; i < latest.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in latest[i]);
                }
                return Results.Ok(views);
            }
        );

        endpoints.MapGet(
            "/api/diagnostics/alerts",
            async (IAlertStore store, CancellationToken ct) =>
            {
                var alerts = await store.GetRecentAsync(100, ct);
                var views = new AlertView[alerts.Length];
                for (int i = 0; i < alerts.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in alerts[i]);
                }
                return Results.Ok(views);
            }
        );

        endpoints.MapGet(
            "/export",
            async (IReadingStore store, CancellationToken ct) =>
            {
                var latest = await store.GetLatestForAllStationsAsync(ct);
                var views = new StationLatestView[latest.Length];
                for (int i = 0; i < latest.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in latest[i]);
                }
                return Results.Ok(views);
            }
        );

        return endpoints;
    }

    private static string ReconnectLabel(string state) =>
        state switch
        {
            "pending" => "reconnecting",
            "succeeded" => "reconnected",
            "failed" => "reconnect failed",
            _ => string.Empty,
        };
}
