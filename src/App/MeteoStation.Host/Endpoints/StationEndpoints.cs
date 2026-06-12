using System.Globalization;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class StationEndpoints
{
    public static IEndpointRouteBuilder MapStationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/stations",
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
                await Stations.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );

        endpoints.MapGet(
            "/stations/{stationId}",
            async (string stationId, IReadingStore readings, HttpContext context, CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(stationId))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsync("Missing stationId.", ct);
                    return;
                }

                var latest = await readings.GetLatestAsync(stationId, ct);
                if (latest is null)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                var model = new HistoryView(
                    DateTimeOffset.UtcNow,
                    stationId,
                    "latest",
                    [ViewMapping.ToView(latest.Value)]
                );
                context.Response.ContentType = "text/html; charset=utf-8";
                await StationDetail.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );

        return endpoints;
    }
}
