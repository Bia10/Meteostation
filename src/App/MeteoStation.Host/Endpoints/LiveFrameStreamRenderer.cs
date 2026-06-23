using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Threading.Channels;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Pipeline;
using Microsoft.Extensions.Logging;

namespace MeteoStation.Host.Endpoints;

internal sealed class LiveFrameStreamRenderer(
    WeatherReadingEventBus readingEvents,
    ILogger<LiveFrameStreamRenderer> logger
)
{
    private const long DomRefreshBudgetBytes = 4L * 1024L * 1024L;
    private const int MinimumDomRefreshSnapshots = 24;
    private const int MaximumDomRefreshSnapshots = 180;
    private static readonly TimeSpan MaximumDomRefreshAge = TimeSpan.FromMinutes(3);
    private static readonly string StreamPaintPadding = new(' ', 4096);

    public async Task RenderAsync(
        HttpContext context,
        string title,
        int intervalSeconds,
        Func<ProcessedWeatherReading, bool>? shouldRenderOnReading,
        Func<Stream, CancellationToken, ValueTask> renderSnapshotAsync,
        bool textGlowEnabled = true,
        bool renderOnReadingEvents = true,
        TimeSpan? maximumDomRefreshAge = null
    )
    {
        var response = context.Response;
        CancellationToken cancellationToken = context.RequestAborted;
        int clampedIntervalSeconds = Math.Clamp(intervalSeconds, 1, 3_600);
        var interval = TimeSpan.FromSeconds(clampedIntervalSeconds);
        TimeSpan effectiveMaximumDomRefreshAge = maximumDomRefreshAge ?? MaximumDomRefreshAge;
        try
        {
            string refreshPath = BuildCurrentPath(context);
            await using var itemBuffer = new MemoryStream();
            try
            {
                await RenderStreamItemAsync(itemBuffer, 1, renderSnapshotAsync, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Initial live stream snapshot rendering failed. Requesting browser refresh.");
                PrepareWidgetResponse(response);
                await response.StartAsync(cancellationToken);
                await WriteFrameStartAsync(response.Body, title, textGlowEnabled, cancellationToken);
                await WriteFrameEndAsync(response.Body, refreshPath, cancellationToken);
                return;
            }

            long firstItemBytes = itemBuffer.Length;
            long domBudgetBytes = CalculateDomRefreshBudgetBytes(firstItemBytes);
            var streamLifetime = Stopwatch.StartNew();

            PrepareWidgetResponse(response);
            await response.StartAsync(cancellationToken);
            await WriteFrameStartAsync(response.Body, title, textGlowEnabled, cancellationToken);
            itemBuffer.Position = 0;
            await itemBuffer.CopyToAsync(response.Body, cancellationToken);
            await response.Body.FlushAsync(cancellationToken);

            using var subscription = renderOnReadingEvents ? readingEvents.Subscribe() : null;
            long accumulatedDomBytes = firstItemBytes;
            long snapshotIndex = 1;
            while (!cancellationToken.IsCancellationRequested)
            {
                if (
                    ShouldRequestDomRefresh(
                        accumulatedDomBytes,
                        domBudgetBytes,
                        streamLifetime.Elapsed,
                        effectiveMaximumDomRefreshAge
                    )
                )
                {
                    break;
                }

                TimeSpan snapshotWait = CalculateSnapshotWait(
                    interval,
                    streamLifetime.Elapsed,
                    effectiveMaximumDomRefreshAge
                );
                if (subscription is null)
                {
                    await Task.Delay(snapshotWait, cancellationToken);
                }
                else
                {
                    await WaitForNextSnapshotAsync(
                        subscription.Reader,
                        snapshotWait,
                        shouldRenderOnReading,
                        cancellationToken
                    );
                }

                if (
                    ShouldRequestDomRefresh(
                        accumulatedDomBytes,
                        domBudgetBytes,
                        streamLifetime.Elapsed,
                        effectiveMaximumDomRefreshAge
                    )
                )
                {
                    break;
                }

                snapshotIndex++;
                ResetBuffer(itemBuffer);
                try
                {
                    await RenderStreamItemAsync(itemBuffer, snapshotIndex, renderSnapshotAsync, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Live stream snapshot rendering failed. Requesting browser refresh.");
                    break;
                }
                accumulatedDomBytes += itemBuffer.Length;
                itemBuffer.Position = 0;
                await itemBuffer.CopyToAsync(response.Body, cancellationToken);
                await response.Body.FlushAsync(cancellationToken);
            }

            if (!cancellationToken.IsCancellationRequested)
            {
                await WriteFrameEndAsync(response.Body, refreshPath, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Browser navigated away or closed the live frame.
        }
    }

    private static void ResetBuffer(MemoryStream buffer)
    {
        buffer.Position = 0;
        buffer.SetLength(0);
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
        Stream output,
        long snapshotIndex,
        Func<Stream, CancellationToken, ValueTask> renderSnapshotAsync,
        CancellationToken cancellationToken
    )
    {
        await WriteStreamItemStartAsync(output, snapshotIndex, cancellationToken);
        await renderSnapshotAsync(output, cancellationToken);
        await WriteStreamItemEndAsync(output, cancellationToken);
    }

    private static void PrepareWidgetResponse(HttpResponse response)
    {
        response.ContentType = "text/html; charset=utf-8";
        response.Headers.CacheControl = "no-store, no-cache, no-transform";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";
        response.Headers["X-Accel-Buffering"] = "no";
    }

    private static long CalculateDomRefreshBudgetBytes(long firstItemBytes) =>
        Math.Max(firstItemBytes, 1L) * CalculateDomRefreshSnapshotCount(firstItemBytes);

    private static ValueTask WriteFrameStartAsync(
        Stream output,
        string title,
        bool textGlowEnabled,
        CancellationToken cancellationToken
    )
    {
        string safeTitle = WebUtility.HtmlEncode(title);
        string bodyClass = textGlowEnabled ? "live-frame-body text-glow-enabled" : "live-frame-body text-glow-disabled";
        return WriteUtf8Async(
            output,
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
                    <link rel="stylesheet" href="/site.css?v=20260623-hypermedia-polish-2">
                    <style>
                    .live-snapshot-stream > .live-stream-item { display: block; }
                    @supports selector(.live-stream-item:has(~ .live-stream-item)) {
                        .live-snapshot-stream > .live-stream-item:has(~ .live-stream-item) { display: none; }
                    }
                    </style>
                </head>
                <body class="{{bodyClass}}">
                <iframe class="live-command-frame" name="live-command-sink" title="Command responses" aria-hidden="true" tabindex="-1"></iframe>
                <main class="live-frame-root">
                <div class="live-snapshot-stream" aria-live="off">
                <!-- stream-paint-padding {{StreamPaintPadding}} -->

                """
            ),
            cancellationToken
        );
    }

    private static ValueTask WriteStreamItemStartAsync(
        Stream output,
        long snapshotIndex,
        CancellationToken cancellationToken
    ) =>
        WriteUtf8Async(
            output,
            string.Create(
                CultureInfo.InvariantCulture,
                $"""
                <section class="live-stream-item" data-live-snapshot="{snapshotIndex}">

                """
            ),
            cancellationToken
        );

    private static ValueTask WriteStreamItemEndAsync(Stream output, CancellationToken cancellationToken) =>
        WriteUtf8Async(
            output,
            """

            </section>

            """,
            cancellationToken
        );

    internal static int CalculateDomRefreshSnapshotCount(long firstItemBytes)
    {
        long safeItemBytes = Math.Max(firstItemBytes, 1L);
        long budgetedSnapshots = DomRefreshBudgetBytes / safeItemBytes;
        return (int)Math.Clamp(budgetedSnapshots, MinimumDomRefreshSnapshots, MaximumDomRefreshSnapshots);
    }

    internal static bool ShouldRequestDomRefresh(
        long accumulatedDomBytes,
        long domBudgetBytes,
        TimeSpan elapsed,
        TimeSpan maximumDomRefreshAge
    ) => accumulatedDomBytes >= domBudgetBytes || elapsed >= maximumDomRefreshAge;

    internal static TimeSpan CalculateSnapshotWait(TimeSpan interval, TimeSpan elapsed, TimeSpan maximumDomRefreshAge)
    {
        if (interval <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        TimeSpan remainingDomAge = maximumDomRefreshAge - elapsed;
        if (remainingDomAge <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        return remainingDomAge < interval ? remainingDomAge : interval;
    }

    private static string BuildCurrentPath(HttpContext context)
    {
        var request = context.Request;
        string path = string.Concat(
            request.PathBase.ToUriComponent(),
            request.Path.ToUriComponent(),
            request.QueryString.ToUriComponent()
        );

        return string.IsNullOrWhiteSpace(path) ? "/" : path;
    }

    private static async ValueTask WriteFrameEndAsync(
        Stream output,
        string refreshPath,
        CancellationToken cancellationToken
    )
    {
        string safeRefreshPath = WebUtility.HtmlEncode(refreshPath);
        await WriteUtf8Async(
            output,
            string.Create(
                CultureInfo.InvariantCulture,
                $$"""

                </div>
                </main>
                <meta http-equiv="refresh" content="0;url={{safeRefreshPath}}">
                </body>
                </html>
                """
            ),
            cancellationToken
        );
        await output.FlushAsync(cancellationToken);
    }

    private static ValueTask WriteUtf8Async(Stream output, string value, CancellationToken cancellationToken) =>
        Utf8StreamWriter.WriteAsync(output, value, cancellationToken);
}
