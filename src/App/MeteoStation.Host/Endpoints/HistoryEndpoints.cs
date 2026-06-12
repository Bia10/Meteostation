using MeteoStation.Abstractions.Storage;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Endpoints;

public static class HistoryEndpoints
{
    public static IEndpointRouteBuilder MapHistoryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/history",
            async (
                string? stationId,
                string? range,
                IReadingStore readings,
                HttpContext context,
                CancellationToken ct
            ) =>
            {
                TimeSpan span = range switch
                {
                    "1h" => TimeSpan.FromHours(1),
                    "7d" => TimeSpan.FromDays(7),
                    _ => TimeSpan.FromHours(24),
                };

                DateTimeOffset to = DateTimeOffset.UtcNow;
                DateTimeOffset from = to - span;

                var rows = await readings.QueryAsync(stationId, from, to, 500, ct);
                var views = new StationLatestView[rows.Length];

                for (int i = 0; i < rows.Length; i++)
                {
                    views[i] = ViewMapping.ToView(in rows[i]);
                }

                context.Response.ContentType = "text/html; charset=utf-8";
                await History
                    .Create(new HistoryView(DateTimeOffset.UtcNow, stationId, range ?? "24h", views))
                    .RenderAsync(context.Response.BodyWriter);
            }
        );
        return endpoints;
    }
}
