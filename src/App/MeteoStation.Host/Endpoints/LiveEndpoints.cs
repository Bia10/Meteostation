using System.Globalization;
using System.Net;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;
using MeteoStation.Pipeline;
using RazorSlices;

namespace MeteoStation.Host.Endpoints;

public static class LiveEndpoints
{
    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/live/dashboard/frame", RenderDashboardFrameAsync);
        endpoints.MapGet("/live/stations/frame", RenderStationsFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/detail", RenderStationDetailFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/summary", RenderStationSummaryFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/charts", RenderStationChartsFrameAsync);
        endpoints.MapGet("/live/command-complete", RenderCommandCompleteAsync);
        return endpoints;
    }

    private static async Task RenderDashboardFrameAsync(
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        IStatusStore statuses,
        AdapterFleetService fleet,
        LiveFrameStreamRenderer renderer,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        await renderer.RenderAsync(
            context,
            "Live dashboard",
            GetStatusSnapshotIntervalSeconds(
                await GetEffectiveOptionsAsync(startupOptions, settings, cancellationToken)
            ),
            null,
            async snapshotCancellationToken =>
            {
                var options = await GetEffectiveOptionsAsync(startupOptions, settings, snapshotCancellationToken);
                var model = await DashboardQuery.LoadAsync(
                    options,
                    readings,
                    statuses,
                    fleet,
                    snapshotCancellationToken
                );
                await LiveDashboardSnapshot.Create(model).RenderAsync(context.Response.Body);
            }
        );
    }

    private static async Task RenderStationsFrameAsync(
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        IStatusStore statuses,
        AdapterFleetService fleet,
        LiveFrameStreamRenderer renderer,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        await renderer.RenderAsync(
            context,
            "Live station readings",
            GetStatusSnapshotIntervalSeconds(
                await GetEffectiveOptionsAsync(startupOptions, settings, cancellationToken)
            ),
            null,
            async snapshotCancellationToken =>
            {
                var options = await GetEffectiveOptionsAsync(startupOptions, settings, snapshotCancellationToken);
                var model = await DashboardQuery.LoadAsync(
                    options,
                    readings,
                    statuses,
                    fleet,
                    snapshotCancellationToken
                );
                await LiveStationsSnapshot.Create(model).RenderAsync(context.Response.Body);
            }
        );
    }

    private static async Task RenderStationDetailFrameAsync(
        string stationId,
        string? range,
        string? metric,
        string? tab,
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        LiveFrameStreamRenderer renderer,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", cancellationToken);
            return;
        }

        string normalizedTab = NormalizeDetailTab(tab);
        var options = await GetEffectiveOptionsAsync(startupOptions, settings, cancellationToken);
        int intervalSeconds =
            normalizedTab == StationDetailTabs.Charts
                ? GetChartSnapshotIntervalSeconds(options)
                : GetStatusSnapshotIntervalSeconds(options);

        await renderer.RenderAsync(
            context,
            $"Live station {stationId}",
            intervalSeconds,
            reading => IsReadingForStation(reading, stationId),
            cancellationToken =>
                RenderStationDetailSnapshotAsync(context, readings, stationId, range, metric, tab, cancellationToken)
        );
    }

    private static async Task RenderStationSummaryFrameAsync(
        string stationId,
        string? range,
        string? metric,
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        LiveFrameStreamRenderer renderer,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", cancellationToken);
            return;
        }

        await renderer.RenderAsync(
            context,
            $"Live station {stationId}",
            GetStatusSnapshotIntervalSeconds(
                await GetEffectiveOptionsAsync(startupOptions, settings, cancellationToken)
            ),
            reading => IsReadingForStation(reading, stationId),
            snapshotCancellationToken =>
                RenderStationSummarySnapshotAsync(
                    context,
                    readings,
                    stationId,
                    range,
                    metric,
                    snapshotCancellationToken
                )
        );
    }

    private static async Task RenderStationChartsFrameAsync(
        string stationId,
        string? range,
        string? metric,
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        LiveFrameStreamRenderer renderer,
        HttpContext context,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", cancellationToken);
            return;
        }

        await renderer.RenderAsync(
            context,
            $"Live charts for {stationId}",
            GetChartSnapshotIntervalSeconds(
                await GetEffectiveOptionsAsync(startupOptions, settings, cancellationToken)
            ),
            reading => IsReadingForStation(reading, stationId),
            async snapshotCancellationToken =>
            {
                var model = await BuildStationChartsViewAsync(
                    readings,
                    stationId,
                    range,
                    metric,
                    snapshotCancellationToken
                );
                await LiveStationChartsSnapshot.Create(model).RenderAsync(context.Response.Body);
            }
        );
    }

    private static int GetStatusSnapshotIntervalSeconds(MeteoStationOptions options) =>
        Math.Clamp(options.Ui.StatusSnapshotSeconds, 1, 3_600);

    private static int GetChartSnapshotIntervalSeconds(MeteoStationOptions options) =>
        Math.Clamp(options.Ui.ChartSnapshotSeconds, 1, 3_600);

    private static async ValueTask<LiveStationChartsView> BuildStationChartsViewAsync(
        IReadingStore readings,
        string stationId,
        string? range,
        string? metric,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset to = DateTimeOffset.UtcNow;
        (TimeSpan span, string rangeLabel) = ReadingRange.Normalize(range);
        DateTimeOffset from = to - span;
        var rows = await readings.QueryAsync(
            stationId,
            from,
            to,
            ReadingRange.GetChartQueryLimit(rangeLabel),
            cancellationToken
        );
        var selectedChart = StationChartCatalog.ResolveDefinition(metric);
        LiveStationChartView[] charts =
        [
            new(
                selectedChart.Label,
                selectedChart.Tone,
                SvgChartRenderer.Render(selectedChart.Metric, rows, rangeLabel)
            ),
        ];

        return new LiveStationChartsView(stationId, rangeLabel, charts);
    }

    private static async ValueTask<MeteoStationOptions> GetEffectiveOptionsAsync(
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        CancellationToken cancellationToken
    )
    {
        await settings.InitializeAsync(cancellationToken);
        return settings.Current.ApplyTo(startupOptions);
    }

    private static async ValueTask RenderStationDetailSnapshotAsync(
        HttpContext context,
        IReadingStore readings,
        string stationId,
        string? range,
        string? metric,
        string? tab,
        CancellationToken cancellationToken
    )
    {
        string normalizedTab = NormalizeDetailTab(tab);
        if (normalizedTab == StationDetailTabs.Analytics)
        {
            await WriteLoadingSnapshotAsync(context.Response, stationId, cancellationToken);
            await context.Response.BodyWriter.FlushAsync(cancellationToken);
        }

        var station = await StationDetailQuery.LoadAsync(stationId, range, metric, tab, readings, cancellationToken);
        if (station is null)
        {
            await WriteWaitingSnapshotAsync(context.Response, stationId, cancellationToken);
            return;
        }

        LiveStationChartsView? charts =
            station.ActiveTab == StationDetailTabs.Charts
                ? await BuildStationChartsViewAsync(
                    readings,
                    station.StationId,
                    station.Range,
                    station.ChartMetric,
                    cancellationToken
                )
                : null;

        if (normalizedTab == StationDetailTabs.Analytics)
        {
            await HideLoadingSnapshotAsync(context.Response, cancellationToken);
        }

        await LiveStationDetailFrame
            .Create(new LiveStationDetailFrameView(station, charts))
            .RenderAsync(context.Response.Body);
    }

    private static async ValueTask RenderStationSummarySnapshotAsync(
        HttpContext context,
        IReadingStore readings,
        string stationId,
        string? range,
        string? metric,
        CancellationToken cancellationToken
    )
    {
        var model = await StationDetailQuery.LoadAsync(stationId, range, metric, null, readings, cancellationToken);
        if (model is null)
        {
            await WriteWaitingSnapshotAsync(context.Response, stationId, cancellationToken);
        }
        else
        {
            await LiveStationSummarySnapshot.Create(model).RenderAsync(context.Response.Body);
        }
    }

    private static Task WriteWaitingSnapshotAsync(
        HttpResponse response,
        string stationId,
        CancellationToken cancellationToken
    )
    {
        string safeStationId = WebUtility.HtmlEncode(stationId);
        return response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                <section class="live-snapshot">
                    <p class="empty-state">Waiting for readings from {safeStationId}.</p>
                </section>

                """
            ),
            cancellationToken
        );
    }

    private static Task WriteLoadingSnapshotAsync(
        HttpResponse response,
        string stationId,
        CancellationToken cancellationToken
    )
    {
        string safeStationId = WebUtility.HtmlEncode(stationId);
        return response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                <section id="station-detail-loading" class="live-snapshot">
                    <p class="empty-state">Loading analytics for {safeStationId}.</p>
                </section>

                """
            ),
            cancellationToken
        );
    }

    private static Task RenderCommandCompleteAsync(HttpContext context, LiveFrameStreamRenderer renderer) =>
        renderer.RenderCommandCompleteAsync(context);

    private static Task HideLoadingSnapshotAsync(HttpResponse response, CancellationToken cancellationToken) =>
        response.WriteAsync(
            """
            <style>
            #station-detail-loading { display: none; }
            </style>

            """,
            cancellationToken
        );

    private static bool IsReadingForStation(ProcessedWeatherReading reading, string stationId) =>
        string.Equals(reading.Endpoint.StationId, stationId, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDetailTab(string? tab) => StationDetailTabs.Normalize(tab);
}
