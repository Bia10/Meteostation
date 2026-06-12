using MeteoStation.Abstractions.Storage;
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
                IReadingStore readings,
                IAlertStore alerts,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                var model = await DashboardQuery.LoadAsync(options, readings, alerts, ct);
                context.Response.ContentType = "text/html; charset=utf-8";
                await Dashboard.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
