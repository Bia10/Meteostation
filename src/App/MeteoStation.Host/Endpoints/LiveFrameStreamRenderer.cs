using System.Globalization;
using System.Net;
using System.Threading.Channels;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Pipeline;

namespace MeteoStation.Host.Endpoints;

internal sealed class LiveFrameStreamRenderer(WeatherReadingEventBus readingEvents)
{
    private const int MaxStreamSnapshots = 72;
    private static readonly string StreamPaintPadding = new(' ', 4096);

    public async Task RenderAsync(
        HttpContext context,
        string title,
        int intervalSeconds,
        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading,
        Func<CancellationToken, ValueTask> renderSnapshotAsync
    )
    {
        var response = context.Response;
        CancellationToken cancellationToken = context.RequestAborted;
        int clampedIntervalSeconds = Math.Clamp(intervalSeconds, 1, 3_600);
        var interval = TimeSpan.FromSeconds(clampedIntervalSeconds);
        try
        {
            PrepareWidgetResponse(response);
            await response.StartAsync(cancellationToken);
            await WriteFrameStartAsync(response, title, cancellationToken);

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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Browser navigated away or closed the live frame.
        }
    }

    public Task RenderCommandCompleteAsync(HttpContext context)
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

    internal static async ValueTask WaitForNextSnapshotAsync(
        ChannelReader<ProcessedWeatherReading> reader,
        TimeSpan interval,
        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading,
        CancellationToken cancellationToken
    )
    {
        if (interval <= TimeSpan.Zero)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(interval);
        while (true)
        {
            while (reader.TryRead(out var reading))
            {
                if (shouldRenderOnReading is null || shouldRenderOnReading(reading))
                {
                    return;
                }
            }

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
        await response.Body.FlushAsync(cancellationToken);
    }

    private static void PrepareWidgetResponse(HttpResponse response)
    {
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store, no-cache, no-transform";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";
        response.Headers["X-Accel-Buffering"] = "no";
    }

    private static Task WriteFrameStartAsync(HttpResponse response, string title, CancellationToken cancellationToken)
    {
        string safeTitle = WebUtility.HtmlEncode(title);
        return response.WriteAsync(
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""
                <!doctype html>
                <html lang="en">
                <head>
                    <meta charset="utf-8">
                    <title>{{safeTitle}}</title>
                    <base target="_top">
                    <meta name="viewport" content="width=device-width, initial-scale=1">
                    <link rel="stylesheet" href="/site.css?v=20260619-calm-live">
                    <style>
                    .live-snapshot-stream > .live-stream-item { display: block; }
                    </style>
                </head>
                <body class="live-frame-body">
                <iframe class="live-command-frame" name="live-command-sink" title="Command responses" aria-hidden="true" tabindex="-1"></iframe>
                <main class="live-frame-root">
                <div class="live-snapshot-stream" aria-live="off">
                <!-- stream-paint-padding {{StreamPaintPadding}} -->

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
        await response.Body.FlushAsync(cancellationToken);
    }
}
