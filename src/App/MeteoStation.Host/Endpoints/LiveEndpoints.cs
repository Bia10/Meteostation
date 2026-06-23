using System.Globalization;
using System.Net;
using MeteoStation.Abstractions.Acquisition;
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
        var initialOptions = await GetEffectiveOptionsAsync(startupOptions, settings, fleet, cancellationToken);
        await renderer.RenderAsync(
            context,
            "Live dashboard",
            GetStatusSnapshotIntervalSeconds(initialOptions),
            null,
            async (output, snapshotCancellationToken) =>
            {
                var options = await GetEffectiveOptionsAsync(
                    startupOptions,
                    settings,
                    fleet,
                    snapshotCancellationToken
                );
                var model = await DashboardQuery.LoadAsync(
                    options,
                    readings,
                    statuses,
                    fleet,
                    snapshotCancellationToken
                );
                await LiveDashboardSnapshot.Create(model).RenderAsync(output);
            },
            textGlowEnabled: initialOptions.Ui.TextGlowEnabled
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
        var initialOptions = await GetEffectiveOptionsAsync(startupOptions, settings, fleet, cancellationToken);
        await renderer.RenderAsync(
            context,
            "Live station readings",
            GetStatusSnapshotIntervalSeconds(initialOptions),
            null,
            async (output, snapshotCancellationToken) =>
            {
                var options = await GetEffectiveOptionsAsync(
                    startupOptions,
                    settings,
                    fleet,
                    snapshotCancellationToken
                );
                var model = await DashboardQuery.LoadAsync(
                    options,
                    readings,
                    statuses,
                    fleet,
                    snapshotCancellationToken
                );
                await LiveStationsSnapshot.Create(model).RenderAsync(output);
            },
            textGlowEnabled: initialOptions.Ui.TextGlowEnabled
        );
    }

    private static async Task RenderStationDetailFrameAsync(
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
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        AdapterFleetService fleet,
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
        var options = await GetEffectiveOptionsAsync(startupOptions, settings, fleet, cancellationToken);
        int intervalSeconds =
            normalizedTab == StationDetailTabs.Charts
                ? GetChartSnapshotIntervalSeconds(options)
                : GetStatusSnapshotIntervalSeconds(options);
        bool renderOnReadingEvents = StationDetailTabs.SupportsReadingTriggeredRefresh(normalizedTab);

        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading = renderOnReadingEvents
            ? reading => IsReadingForStation(reading, stationId)
            : null;

        await renderer.RenderAsync(
            context,
            $"Live station {stationId}",
            intervalSeconds,
            shouldRenderOnReading,
            (output, cancellationToken) =>
                RenderStationDetailSnapshotAsync(
                    output,
                    readings,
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
                    cancellationToken
                ),
            textGlowEnabled: options.Ui.TextGlowEnabled,
            renderOnReadingEvents: renderOnReadingEvents
        );
    }

    private static async Task RenderStationSummaryFrameAsync(
        string stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? metric,
        string? scale,
        string? timeScale,
        string? yMin,
        string? yMax,
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        AdapterFleetService fleet,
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

        var initialOptions = await GetEffectiveOptionsAsync(startupOptions, settings, fleet, cancellationToken);
        await renderer.RenderAsync(
            context,
            $"Live station {stationId}",
            GetStatusSnapshotIntervalSeconds(initialOptions),
            reading => IsReadingForStation(reading, stationId),
            (output, snapshotCancellationToken) =>
                RenderStationSummarySnapshotAsync(
                    output,
                    readings,
                    stationId,
                    range,
                    timeAmount,
                    timeUnit,
                    metric,
                    snapshotCancellationToken
                ),
            textGlowEnabled: initialOptions.Ui.TextGlowEnabled
        );
    }

    private static async Task RenderStationChartsFrameAsync(
        string stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? metric,
        string? scale,
        string? timeScale,
        string? yMin,
        string? yMax,
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        IReadingStore readings,
        AdapterFleetService fleet,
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

        var initialOptions = await GetEffectiveOptionsAsync(startupOptions, settings, fleet, cancellationToken);
        await renderer.RenderAsync(
            context,
            $"Live charts for {stationId}",
            GetChartSnapshotIntervalSeconds(initialOptions),
            static _ => false,
            async (output, snapshotCancellationToken) =>
            {
                var model = await BuildStationChartsViewAsync(
                    readings,
                    stationId,
                    range,
                    timeAmount,
                    timeUnit,
                    metric,
                    scale,
                    timeScale,
                    yMin,
                    yMax,
                    snapshotCancellationToken
                );
                await LiveStationChartsSnapshot.Create(model).RenderAsync(output);
            },
            textGlowEnabled: initialOptions.Ui.TextGlowEnabled,
            renderOnReadingEvents: false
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
        string? timeAmount,
        string? timeUnit,
        string? metric,
        string? scale,
        string? timeScale,
        string? yMin,
        string? yMax,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset to = DateTimeOffset.UtcNow;
        ChartTimeRangeSelection timeRange = ChartTimeRange.Normalize(range, timeAmount, timeUnit);
        DateTimeOffset from = to - timeRange.Span;
        TimeZoneInfo displayTimeZone = TimeZoneInfo.Local;
        var rows = await readings.QueryChartAsync(
            stationId,
            from,
            to,
            ChartTimeRange.GetChartQueryLimit(timeRange),
            cancellationToken
        );
        var selectedChart = StationChartCatalog.ResolveDefinition(metric);
        ChartScaleSelection chartScale = ChartScale.Normalize(scale, yMin, yMax);
        ChartTimeScaleSelection chartTimeScale = ChartTimeScale.Normalize(timeScale);
        LiveStationChartView[] charts =
        [
            new(
                selectedChart.Label,
                selectedChart.Tone,
                SvgChartRenderer.Render(
                    selectedChart.Metric,
                    rows,
                    timeRange.Label,
                    chartScale,
                    from,
                    to,
                    displayTimeZone,
                    chartTimeScale
                )
            ),
        ];

        return new LiveStationChartsView(
            stationId,
            timeRange.Label,
            chartScale.Mode,
            chartTimeScale.Mode,
            chartScale.Minimum,
            chartScale.Maximum,
            charts
        );
    }

    private static async ValueTask<MeteoStationOptions> GetEffectiveOptionsAsync(
        MeteoStationOptions startupOptions,
        IMeteoStationSettings settings,
        AdapterFleetService fleet,
        CancellationToken cancellationToken
    )
    {
        await settings.InitializeAsync(cancellationToken);
        return fleet.GetEffectiveOptions(settings.Current.ApplyTo(startupOptions));
    }

    private static async ValueTask RenderStationDetailSnapshotAsync(
        Stream output,
        IReadingStore readings,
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
        CancellationToken cancellationToken
    )
    {
        var station = await StationDetailQuery.LoadAsync(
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
            cancellationToken
        );
        if (station is null)
        {
            await WriteWaitingSnapshotAsync(output, stationId, cancellationToken);
            return;
        }

        LiveStationChartsView? charts =
            station.ActiveTab == StationDetailTabs.Charts
                ? await BuildStationChartsViewAsync(
                    readings,
                    station.StationId,
                    station.RangeQuery,
                    station.TimeAmount,
                    station.TimeUnit,
                    station.ChartMetric,
                    scale,
                    timeScale,
                    yMin,
                    yMax,
                    cancellationToken
                )
                : null;

        await LiveStationDetailFrame.Create(new LiveStationDetailFrameView(station, charts)).RenderAsync(output);
    }

    private static async ValueTask RenderStationSummarySnapshotAsync(
        Stream output,
        IReadingStore readings,
        string stationId,
        string? range,
        string? timeAmount,
        string? timeUnit,
        string? metric,
        CancellationToken cancellationToken
    )
    {
        var model = await StationDetailQuery.LoadAsync(
            stationId,
            range,
            timeAmount,
            timeUnit,
            metric,
            null,
            null,
            null,
            null,
            null,
            readings,
            cancellationToken
        );
        if (model is null)
        {
            await WriteWaitingSnapshotAsync(output, stationId, cancellationToken);
        }
        else
        {
            await LiveStationSummarySnapshot.Create(model).RenderAsync(output);
        }
    }

    private static ValueTask WriteWaitingSnapshotAsync(
        Stream output,
        string stationId,
        CancellationToken cancellationToken
    )
    {
        string safeStationId = WebUtility.HtmlEncode(stationId);
        return WriteUtf8Async(
            output,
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

    private static Task RenderCommandCompleteAsync(HttpContext context, LiveFrameStreamRenderer renderer) =>
        renderer.RenderCommandCompleteAsync(context);

    private static bool IsReadingForStation(ProcessedWeatherReading reading, string stationId) =>
        string.Equals(reading.Endpoint.StationId, stationId, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDetailTab(string? tab) => StationDetailTabs.Normalize(tab);

    private static ValueTask WriteUtf8Async(Stream output, string value, CancellationToken cancellationToken) =>
        Utf8StreamWriter.WriteAsync(output, value, cancellationToken);
}
