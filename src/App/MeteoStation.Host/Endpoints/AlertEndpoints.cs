using MeteoStation.Abstractions.Storage;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/alerts",
            async (IAlertStore alerts, HttpContext context, CancellationToken ct) =>
            {
                var rows = await alerts.GetRecentAsync(100, ct);
                var views = new AlertView[rows.Length];

                for (int i = 0; i < rows.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in rows[i]);
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await Alerts
                    .Create(new AlertListView(DateTimeOffset.UtcNow, views))
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
