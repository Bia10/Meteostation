using MeteoStation.Abstractions.Storage;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class StatusEndpoints
{
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/status",
            async (
                MeteoStationOptions options,
                IReadingStore readings,
                AdapterFleetService fleet,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                var latest = await readings.GetLatestForAllStationsAsync(ct);
                var views = new StationLatestView[latest.Length];

                for (int i = 0; i < latest.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in latest[i]);
                }

                var adapterViews = new AdapterStatusView[options.Adapters.Length];
                for (int i = 0; i < options.Adapters.Length; i++)
                {
                    var adapter = options.Adapters[i];
                    bool isConnected = fleet.IsAdapterActive(adapter.Serial);
                    adapterViews[i] = new AdapterStatusView(
                        adapter.Name,
                        adapter.Serial,
                        isConnected,
                        adapter.Sensors.Length
                    );
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await Status
                    .Create(new StatusView(DateTimeOffset.UtcNow, "Host running", views, adapterViews))
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
