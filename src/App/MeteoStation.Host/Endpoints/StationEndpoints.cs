using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;

namespace MeteoStation.Host.Endpoints;

public static class StationEndpoints
{
    public static IEndpointRouteBuilder MapStationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/stations",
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
                var effectiveOptions = fleet.GetEffectiveOptions(settings.Current.ApplyTo(options));
                var model = await DashboardQuery.LoadAsync(effectiveOptions, readings, statuses, fleet, ct);
                context.Response.ContentType = "text/html; charset=utf-8";
                await Stations.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );

        endpoints.MapGet(
            "/stations/{stationId}",
            async (
                string stationId,
                string? range,
                string? timeAmount,
                string? timeUnit,
                string? metric,
                string? scale,
                string? timeScale,
                string? yMin,
                string? yMax,
                string? tab,
                IMeteoStationSettings settings,
                IReadingStore readings,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                if (string.IsNullOrWhiteSpace(stationId))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsync("Missing stationId.", ct);
                    return;
                }

                await settings.InitializeAsync(ct);
                bool textGlowEnabled = settings.Current.Ui.TextGlowEnabled;
                var model = await StationDetailQuery.LoadShellAsync(
                    stationId,
                    range,
                    timeAmount,
                    timeUnit,
                    metric,
                    scale,
                    timeScale,
                    yMin,
                    yMax,
                    tab,
                    readings,
                    ct
                );
                if (model is null)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await StationDetail
                    .Create(model with { TextGlowEnabled = textGlowEnabled })
                    .RenderAsync(context.Response.BodyWriter);
            }
        );

        return endpoints;
    }
}
