using MeteoStation.Abstractions.Storage;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;

namespace MeteoStation.Host.Endpoints;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/",
            async (
                MeteoStationOptions options,
                IMeteoStationSettings settings,
                IReadingStore readings,
                IStatusStore statuses,
                AdapterFleetService fleet,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                await settings.InitializeAsync(ct);
                var model = await DashboardQuery.LoadAsync(
                    settings.Current.ApplyTo(options),
                    readings,
                    statuses,
                    fleet,
                    ct
                );
                context.Response.ContentType = "text/html; charset=utf-8";
                await Dashboard.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
