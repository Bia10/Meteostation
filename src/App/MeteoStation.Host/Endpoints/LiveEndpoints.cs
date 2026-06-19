using System.Globalization;
using System.Net;
using System.Threading.Channels;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;
using MeteoStation.Host.Slices;
using MeteoStation.Host.UiModels;
using MeteoStation.Pipeline;

namespace MeteoStation.Host.Endpoints;

public static class LiveEndpoints
{
    private const int MaxStreamSnapshots = 72;
    private static readonly string StreamPaintPadding = new(' ', 4096);
    private static readonly (string Path, string Metric, string Title, string Tone)[] ChartDefinitions =
    [
        ("temperature.svg", "temperature", "Temperature", "heat"),
        ("humidity.svg", "humidity", "Humidity", "water"),
        ("pressure.svg", "pressure", "Pressure", "sky"),
        ("gas_score_percent.svg", "gas_score_percent", "Gas Score", "leaf"),
        ("dew_point_c.svg", "dew_point_c", "Dew Point", "violet"),
        ("vpd.svg", "vpd", "VPD", "rose"),
        ("apparent_temperature_c.svg", "apparent_temperature_c", "Apparent Temperature", "amber"),
        ("estimated_iaq_index.svg", "estimated_iaq_index", "Estimated IAQ", "mint"),
    ];

    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/live/dashboard/frame", (RequestDelegate)RenderDashboardFrameAsync);
        endpoints.MapGet("/live/stations/frame", (RequestDelegate)RenderStationsFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/detail", (RequestDelegate)RenderStationDetailFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/summary", (RequestDelegate)RenderStationSummaryFrameAsync);
        endpoints.MapGet("/live/stations/{stationId}/charts", (RequestDelegate)RenderStationChartsFrameAsync);
        endpoints.MapGet("/live/command-complete", (RequestDelegate)RenderCommandCompleteAsync);
        return endpoints;
    }

    private static async Task RenderDashboardFrameAsync(HttpContext context)
    {
        var readings = context.RequestServices.GetRequiredService<IReadingStore>();
        var statuses = context.RequestServices.GetRequiredService<IStatusStore>();
        var fleet = context.RequestServices.GetRequiredService<AdapterFleetService>();

        await RenderFrameStreamAsync(
            context,
            "Live dashboard",
            GetStatusSnapshotIntervalSeconds(await GetEffectiveOptionsAsync(context)),
            null,
            async cancellationToken =>
            {
                var options = await GetEffectiveOptionsAsync(context);
                var model = await DashboardQuery.LoadAsync(options, readings, statuses, fleet, cancellationToken);
                await LiveDashboardSnapshot.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );
    }

    private static async Task RenderStationsFrameAsync(HttpContext context)
    {
        var readings = context.RequestServices.GetRequiredService<IReadingStore>();
        var statuses = context.RequestServices.GetRequiredService<IStatusStore>();
        var fleet = context.RequestServices.GetRequiredService<AdapterFleetService>();

        await RenderFrameStreamAsync(
            context,
            "Live station readings",
            GetStatusSnapshotIntervalSeconds(await GetEffectiveOptionsAsync(context)),
            null,
            async cancellationToken =>
            {
                var options = await GetEffectiveOptionsAsync(context);
                var model = await DashboardQuery.LoadAsync(options, readings, statuses, fleet, cancellationToken);
                await LiveStationsSnapshot.Create(model).RenderAsync(context.Response.BodyWriter);
            }
        );
    }

    private static async Task RenderStationDetailFrameAsync(HttpContext context)
    {
        string? stationId = Convert.ToString(context.Request.RouteValues["stationId"], CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", context.RequestAborted);
            return;
        }

        string? range = GetQueryString(context, "range");
        string? metric = GetQueryString(context, "metric");
        string? tab = GetQueryString(context, "tab");
        string normalizedTab = NormalizeDetailTab(tab);
        var readings = context.RequestServices.GetRequiredService<IReadingStore>();
        var options = await GetEffectiveOptionsAsync(context);
        int intervalSeconds =
            normalizedTab == "charts"
                ? GetChartSnapshotIntervalSeconds(options)
                : GetStatusSnapshotIntervalSeconds(options);

        await RenderFrameStreamAsync(
            context,
            $"Live station {stationId}",
            intervalSeconds,
            reading => IsReadingForStation(reading, stationId),
            cancellationToken =>
                RenderStationDetailSnapshotAsync(context, readings, stationId, range, metric, tab, cancellationToken)
        );
    }

    private static async Task RenderStationSummaryFrameAsync(HttpContext context)
    {
        string? stationId = Convert.ToString(context.Request.RouteValues["stationId"], CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", context.RequestAborted);
            return;
        }

        string? range = GetQueryString(context, "range");
        string? metric = GetQueryString(context, "metric");
        var readings = context.RequestServices.GetRequiredService<IReadingStore>();

        await RenderFrameStreamAsync(
            context,
            $"Live station {stationId}",
            GetStatusSnapshotIntervalSeconds(await GetEffectiveOptionsAsync(context)),
            reading => IsReadingForStation(reading, stationId),
            cancellationToken =>
                RenderStationSummarySnapshotAsync(context, readings, stationId, range, metric, cancellationToken)
        );
    }

    private static async Task RenderStationChartsFrameAsync(HttpContext context)
    {
        string? stationId = Convert.ToString(context.Request.RouteValues["stationId"], CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(stationId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing stationId.", context.RequestAborted);
            return;
        }

        string? range = GetQueryString(context, "range");
        string? metric = GetQueryString(context, "metric");
        var readings = context.RequestServices.GetRequiredService<IReadingStore>();

        await RenderFrameStreamAsync(
            context,
            $"Live charts for {stationId}",
            GetChartSnapshotIntervalSeconds(await GetEffectiveOptionsAsync(context)),
            reading => IsReadingForStation(reading, stationId),
            async cancellationToken =>
            {
                var model = await BuildStationChartsViewAsync(readings, stationId, range, metric, cancellationToken);
                await LiveStationChartsSnapshot.Create(model).RenderAsync(context.Response.BodyWriter);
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
        (TimeSpan span, string rangeLabel) = NormalizeRange(range);
        DateTimeOffset from = to - span;
        var rows = await readings.QueryAsync(
            stationId,
            from,
            to,
            ChartEndpoints.GetQueryLimit(rangeLabel),
            cancellationToken
        );
        var selectedChart = ResolveChartDefinition(metric);
        var stationQuery = Uri.EscapeDataString(stationId);
        var rangeQuery = Uri.EscapeDataString(rangeLabel);
        LiveStationChartView[] charts =
        [
            new(
                selectedChart.Title,
                selectedChart.Tone,
                $"/charts/{selectedChart.Path}?stationId={stationQuery}&range={rangeQuery}",
                SvgChartRenderer.Render(selectedChart.Metric, rows, rangeLabel)
            ),
        ];

        return new LiveStationChartsView(stationId, rangeLabel, charts);
    }

    private static async ValueTask<MeteoStationOptions> GetEffectiveOptionsAsync(HttpContext context)
    {
        var startupOptions = context.RequestServices.GetRequiredService<MeteoStationOptions>();
        var settings = context.RequestServices.GetRequiredService<IMeteoStationSettings>();
        await settings.InitializeAsync(context.RequestAborted);
        return settings.Current.ApplyTo(startupOptions);
    }

    private static async Task RenderFrameStreamAsync(
        HttpContext context,
        string title,
        int intervalSeconds,
        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading,
        Func<CancellationToken, ValueTask> renderSnapshotAsync
    )
    {
        var response = context.Response;
        CancellationToken cancellationToken = context.RequestAborted;
        var interval = TimeSpan.FromSeconds(intervalSeconds);
        var readingEvents = context.RequestServices.GetRequiredService<WeatherReadingEventBus>();
        string refreshPath = BuildFrameRefreshPath(context);
        PrepareWidgetResponse(response);
        await response.StartAsync(cancellationToken);
        await WriteFrameStartAsync(response, title, refreshPath, cancellationToken);

        using var subscription = readingEvents.Subscribe();
        await RenderStreamItemAsync(response, 1, renderSnapshotAsync, cancellationToken);

        int snapshotIndex = 1;
        while (!cancellationToken.IsCancellationRequested && snapshotIndex < MaxStreamSnapshots)
        {
            await WaitForNextSnapshotAsync(subscription.Reader, interval, shouldRenderOnReading, cancellationToken);
            snapshotIndex++;
            await RenderStreamItemAsync(response, snapshotIndex, renderSnapshotAsync, cancellationToken);
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            await WriteFrameEndAsync(response, cancellationToken);
        }
    }

    private static async ValueTask RenderStreamItemAsync(
        HttpResponse response,
        int snapshotIndex,
        Func<CancellationToken, ValueTask> renderSnapshotAsync,
        CancellationToken cancellationToken
    )
    {
        await WriteStreamItemStartAsync(response, snapshotIndex, cancellationToken);
        await renderSnapshotAsync(cancellationToken);
        await WriteStreamItemEndAsync(response, snapshotIndex, cancellationToken);
        await response.BodyWriter.FlushAsync(cancellationToken);
    }

    private static async ValueTask WaitForNextSnapshotAsync(
        ChannelReader<ProcessedWeatherReading> reader,
        TimeSpan interval,
        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading,
        CancellationToken cancellationToken
    )
    {
        var deadline = DateTimeOffset.UtcNow + interval;

        // Coalesce reading signals during the cadence window; a sensor event is not itself permission to redraw.
        while (true)
        {
            while (reader.TryRead(out var reading))
            {
                _ = shouldRenderOnReading is null || shouldRenderOnReading(reading);
            }

            TimeSpan remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(remaining);

            try
            {
                if (!await reader.WaitToReadAsync(timeout.Token))
                {
                    return;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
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
        if (normalizedTab == "analytics")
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
            station.ActiveTab == "charts"
                ? await BuildStationChartsViewAsync(
                    readings,
                    station.StationId,
                    station.Range,
                    station.ChartMetric,
                    cancellationToken
                )
                : null;

        if (normalizedTab == "analytics")
        {
            await HideLoadingSnapshotAsync(context.Response, cancellationToken);
        }

        await LiveStationDetailFrame
            .Create(new LiveStationDetailFrameView(station, charts))
            .RenderAsync(context.Response.BodyWriter);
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
            await LiveStationSummarySnapshot.Create(model).RenderAsync(context.Response.BodyWriter);
        }
    }

    private static string BuildFrameRefreshPath(HttpContext context) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{context.Request.PathBase}{context.Request.Path}{context.Request.QueryString}"
        );

    private static void PrepareWidgetResponse(HttpResponse response)
    {
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store, no-cache, no-transform";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";
        response.Headers["X-Accel-Buffering"] = "no";
    }

    private static Task WriteFrameStartAsync(
        HttpResponse response,
        string title,
        string refreshPath,
        CancellationToken cancellationToken
    )
    {
        string safeTitle = WebUtility.HtmlEncode(title);
        string safeRefreshPath = WebUtility.HtmlEncode(refreshPath);
        return response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                <!doctype html>
                <html lang="en">
                <head>
                    <meta charset="utf-8">
                    <title>{safeTitle}</title>
                    <base target="_top">
                    <meta name="viewport" content="width=device-width, initial-scale=1">
                    <meta http-equiv="refresh" content="0;url={safeRefreshPath}">
                    <link rel="stylesheet" href="/site.css?v=20260619-calm-live">
                </head>
                <body class="live-frame-body">
                <iframe class="live-command-frame" name="live-command-sink" title="Command responses" aria-hidden="true" tabindex="-1"></iframe>
                <main class="live-frame-root">
                <div class="live-snapshot-stream" aria-live="off">
                <!-- stream-paint-padding {StreamPaintPadding} -->

                """
            ),
            cancellationToken
        );
    }

    private static Task WriteStreamItemStartAsync(
        HttpResponse response,
        int snapshotIndex,
        CancellationToken cancellationToken
    ) =>
        response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                <section class="live-stream-item" data-live-snapshot="{snapshotIndex}">

                """
            ),
            cancellationToken
        );

    private static Task WriteStreamItemEndAsync(
        HttpResponse response,
        int snapshotIndex,
        CancellationToken cancellationToken
    ) =>
        response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""

                </section>
                <style>
                .live-snapshot-stream > .live-stream-item { display: none; }
                .live-snapshot-stream > .live-stream-item[data-live-snapshot="{{snapshotIndex}}"] { display: block; }
                </style>

                """
            ),
            cancellationToken
        );

    private static async Task WriteFrameEndAsync(HttpResponse response, CancellationToken cancellationToken)
    {
        await response.WriteAsync(
            """

            </div>
            </main>
            </body>
            </html>
            """,
            cancellationToken
        );
        await response.BodyWriter.FlushAsync(cancellationToken);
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

    private static Task RenderCommandCompleteAsync(HttpContext context)
    {
        PrepareWidgetResponse(context.Response);
        return context.Response.WriteAsync(
            """
            <!doctype html>
            <html lang="en">
            <head>
                <meta charset="utf-8">
                <title>Command complete</title>
            </head>
            <body></body>
            </html>
            """,
            context.RequestAborted
        );
    }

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

    private static string? GetQueryString(HttpContext context, string key) =>
        context.Request.Query.TryGetValue(key, out var values) ? values.ToString() : null;

    private static (string Path, string Metric, string Title, string Tone) ResolveChartDefinition(string? metric)
    {
        if (!string.IsNullOrWhiteSpace(metric))
        {
            for (int chartIndex = 0; chartIndex < ChartDefinitions.Length; chartIndex++)
            {
                if (string.Equals(ChartDefinitions[chartIndex].Metric, metric, StringComparison.OrdinalIgnoreCase))
                {
                    return ChartDefinitions[chartIndex];
                }
            }
        }

        return ChartDefinitions[0];
    }

    private static (TimeSpan Span, string Label) NormalizeRange(string? range) =>
        range switch
        {
            "1h" => (TimeSpan.FromHours(1), "1h"),
            "7d" => (TimeSpan.FromDays(7), "7d"),
            _ => (TimeSpan.FromHours(24), "24h"),
        };

    private static string NormalizeDetailTab(string? tab) =>
        tab switch
        {
            "details" => "details",
            "moisture" => "moisture",
            "atmosphere" => "atmosphere",
            "air" => "air",
            "analytics" => "analytics",
            _ => "charts",
        };
}
