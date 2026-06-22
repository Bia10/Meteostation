using MeteoStation.Abstractions.Acquisition;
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
            async (
                MeteoStationOptions options,
                IMeteoStationSettings settings,
                IReadingStore readings,
                IStatusStore statuses,
                AdapterFleetService fleet,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                var effectiveOptions = fleet.GetEffectiveOptions(settings.Current.ApplyTo(options));
                var topology = await DashboardQuery.LoadAsync(effectiveOptions, readings, statuses, fleet, ct);
                var statusViews = new AdapterStatusView[topology.Adapters.Length];
                for (int i = 0; i < topology.Adapters.Length; i++)
                {
                    statusViews[i] = new AdapterStatusView(
                        topology.Adapters[i].Name,
                        topology.Adapters[i].Serial,
                        topology.Adapters[i].IsConnected,
                        topology.Adapters[i].HardwareState,
                        topology.Adapters[i].HardwareLabel,
                        topology.Adapters[i].HardwareMessage,
                        topology.Adapters[i].Sensors.Length,
                        topology.Adapters[i].I2cFrequencyKHz,
                        topology.Adapters[i].ActiveI2cFrequencyKHz,
                        topology.Adapters[i].ReconnectState,
                        topology.Adapters[i].ReconnectLabel,
                        topology.Adapters[i].ReconnectRequestedAtUtc,
                        topology.Adapters[i].ReconnectCompletedAtUtc,
                        topology.Adapters[i].ReconnectMessage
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
            async (IAlertStore store, IReadingStore readings, CancellationToken ct) =>
            {
                var alerts = await store.GetRecentAsync(100, ct);
                IReadOnlyDictionary<string, StationDisplayNames> stationDisplayNames = StationDisplayLookup.Create(
                    await readings.GetLatestForAllStationsAsync(ct)
                );
                var views = new AlertView[alerts.Length];
                for (int i = 0; i < alerts.Length; i++)
                {
                    views[i] = ViewMapping.ToView(
                        in alerts[i],
                        StationDisplayLookup.Resolve(stationDisplayNames, alerts[i].StationId).StationName
                    );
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
}
