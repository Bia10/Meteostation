using System.Text;
using System.Threading.Channels;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.Endpoints;
using MeteoStation.Pipeline;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace MeteoStation.Host.Tests;

public class LiveFrameStreamRendererTests
{
    [Test]
    public async Task RenderAsync_ShouldEmitOpenStreamWithoutHeadRefresh(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        using var requestAbort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.Request.QueryString = new QueryString("?range=custom&timeAmount=1");
        context.RequestAborted = requestAbort.Token;
        context.Response.Body = responseBody;
        int snapshotRenderCount = 0;

        await renderer.RenderAsync(
            context,
            "Live test",
            20,
            null,
            async (output, snapshotCancellationToken) =>
            {
                snapshotRenderCount++;
                await WriteUtf8Async(
                    output,
                    """<div id="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(250));
            },
            renderOnReadingEvents: false
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).DoesNotContain("http-equiv=\"refresh\"");
        await Assert.That(html).DoesNotContain("<script>");
        await Assert.That(html).Contains(""".live-snapshot-stream > .live-stream-item { display: block; }""");
        await Assert.That(html).Contains("""@supports selector(.live-stream-item:has(~ .live-stream-item))""");
        await Assert.That(html).Contains(""".live-snapshot-stream > .live-stream-item:has(~ .live-stream-item)""");
        await Assert.That(html).DoesNotContain("_liveStream");
        await Assert.That(html).Contains("""<div id="snapshot-body">Snapshot content</div>""");
        await Assert.That(snapshotRenderCount).IsEqualTo(1);
    }

    [Test]
    public async Task RenderAsync_ShouldFlushFrameStartBeforeInitialSnapshotCompletes(
        CancellationToken cancellationToken
    )
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new ObservedWriteStream(
            """<div class="live-snapshot-stream" aria-live="off">"""
        );
        using var requestAbort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = requestAbort.Token;
        context.Response.Body = responseBody;
        var snapshotStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSnapshot = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task renderTask = renderer.RenderAsync(
            context,
            "Live test",
            20,
            null,
            async (output, snapshotCancellationToken) =>
            {
                snapshotStarted.SetResult();
                await releaseSnapshot.Task.WaitAsync(snapshotCancellationToken);
                await WriteUtf8Async(
                    output,
                    """<div id="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(25));
            },
            renderOnReadingEvents: false
        );

        await snapshotStarted.Task.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
        await responseBody.MarkerWritten.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);

        string htmlBeforeSnapshot = responseBody.GetText();
        await Assert.That(htmlBeforeSnapshot).Contains("""<div class="live-snapshot-stream" aria-live="off">""");
        await Assert.That(htmlBeforeSnapshot).DoesNotContain("""<div id="snapshot-body">Snapshot content</div>""");

        releaseSnapshot.SetResult();
        await renderTask.WaitAsync(cancellationToken);

        string html = responseBody.GetText();
        await Assert.That(html).Contains("""<div id="snapshot-body">Snapshot content</div>""");
    }

    [Test]
    public async Task RenderAsync_ShouldEmitPinnedContentOutsideSnapshotStream(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        using var requestAbort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = requestAbort.Token;
        context.Response.Body = responseBody;

        await renderer.RenderAsync(
            context,
            "Live test",
            20,
            null,
            async (output, snapshotCancellationToken) =>
            {
                await WriteUtf8Async(
                    output,
                    """<div id="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(100));
            },
            renderOnReadingEvents: false,
            renderPinnedContentAsync: async (output, pinnedCancellationToken) =>
                await WriteUtf8Async(
                    output,
                    """<form class="live-frame-pinned-controls" id="scale-controls"></form>""",
                    pinnedCancellationToken
                )
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        int pinnedControlsIndex = html.IndexOf("id=\"scale-controls\"", StringComparison.Ordinal);
        int streamIndex = html.IndexOf("class=\"live-snapshot-stream\"", StringComparison.Ordinal);

        await Assert.That(pinnedControlsIndex).IsGreaterThan(0);
        await Assert.That(streamIndex).IsGreaterThan(pinnedControlsIndex);
        await Assert.That(html).Contains("""<div id="snapshot-body">Snapshot content</div>""");
    }

    [Test]
    public async Task RenderAsync_ShouldRequestImmediateRefresh_WhenDomBudgetCompletes(
        CancellationToken cancellationToken
    )
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.Request.QueryString = new QueryString("?range=custom&timeAmount=1");
        context.RequestAborted = cancellationToken;
        context.Response.Body = responseBody;
        string snapshotPayload = new('x', 180_000);
        bool pumpComplete = false;
        var pumpTask = Task.Run(
            async () =>
            {
                while (!Volatile.Read(ref pumpComplete) && !cancellationToken.IsCancellationRequested)
                {
                    readingEvents.Publish(CreateProcessedReading("target"));
                    await Task.Delay(1, cancellationToken);
                }
            },
            cancellationToken
        );

        try
        {
            await renderer.RenderAsync(
                context,
                "Live test",
                60,
                null,
                async (output, snapshotCancellationToken) =>
                {
                    await WriteUtf8Async(
                        output,
                        string.Concat("""<div class="snapshot-body">""", snapshotPayload, "</div>"),
                        snapshotCancellationToken
                    );
                }
            );
        }
        finally
        {
            Volatile.Write(ref pumpComplete, true);
            await pumpTask.WaitAsync(cancellationToken);
        }

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert
            .That(html)
            .Contains("""<meta http-equiv="refresh" content="0;url=/live/test/frame?range=custom&amp;timeAmount=1">""");
        await Assert.That(html).Contains("</html>");
        await Assert.That(html).Contains("data-live-snapshot=\"24\"");
    }

    [Test]
    public async Task RenderAsync_ShouldIncludeSnapshotBodyInsideStreamItem(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        using var requestAbort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = requestAbort.Token;
        context.Response.Body = responseBody;

        await renderer.RenderAsync(
            context,
            "Live test",
            1,
            null,
            async (output, snapshotCancellationToken) =>
            {
                await WriteUtf8Async(
                    output,
                    """<div id="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(100));
            },
            renderOnReadingEvents: false
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).Contains("""<section class="live-stream-item" data-live-snapshot="1">""");
        await Assert.That(html).Contains("""<div id="snapshot-body">Snapshot content</div>""");
    }

    [Test]
    public async Task RenderAsync_ShouldNotEmitPerSnapshotDisplayStyles(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        using var requestAbort = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = requestAbort.Token;
        context.Response.Body = responseBody;

        await renderer.RenderAsync(
            context,
            "Live test",
            1,
            null,
            async (output, snapshotCancellationToken) =>
            {
                await WriteUtf8Async(
                    output,
                    """<div class="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(250));
            },
            renderOnReadingEvents: false
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).Contains("""<section class="live-stream-item" data-live-snapshot="1">""");
        await Assert.That(html).Contains(""".live-snapshot-stream > .live-stream-item { display: block; }""");
        await Assert
            .That(html)
            .Contains(""".live-snapshot-stream > .live-stream-item:has(~ .live-stream-item) { display: none; }""");
        await Assert.That(html).DoesNotContain("""data-live-snapshot="1"]""");
    }

    [Test]
    public async Task CalculateDomRefreshSnapshotCount_ShouldClampToMeasuredDomBudget(
        CancellationToken cancellationToken
    )
    {
        await Assert.That(LiveFrameStreamRenderer.CalculateDomRefreshSnapshotCount(1)).IsEqualTo(180);
        await Assert.That(LiveFrameStreamRenderer.CalculateDomRefreshSnapshotCount(4L * 1024L * 1024L)).IsEqualTo(24);
    }

    [Test]
    public async Task ShouldRequestDomRefresh_ShouldUseBudgetAsHardCap_AndAgeAsFallback(
        CancellationToken cancellationToken
    )
    {
        await Assert
            .That(
                LiveFrameStreamRenderer.ShouldRequestDomRefresh(
                    4L * 1024L * 1024L,
                    4L * 1024L * 1024L,
                    TimeSpan.FromMinutes(2),
                    TimeSpan.FromMinutes(3)
                )
            )
            .IsTrue();
        await Assert
            .That(
                LiveFrameStreamRenderer.ShouldRequestDomRefresh(
                    2L * 1024L * 1024L,
                    4L * 1024L * 1024L,
                    TimeSpan.FromMinutes(2),
                    TimeSpan.FromMinutes(3)
                )
            )
            .IsFalse();
        await Assert
            .That(
                LiveFrameStreamRenderer.ShouldRequestDomRefresh(
                    2L * 1024L * 1024L,
                    4L * 1024L * 1024L,
                    TimeSpan.FromMinutes(3),
                    TimeSpan.FromMinutes(3)
                )
            )
            .IsTrue();
        await Assert
            .That(
                LiveFrameStreamRenderer.ShouldRequestDomRefresh(
                    4L * 1024L * 1024L,
                    4L * 1024L * 1024L,
                    TimeSpan.FromMinutes(2),
                    TimeSpan.FromMinutes(3)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task CalculateSnapshotWait_ShouldStop_WhenRemainingDomAgeIsBelowTimerResolution(
        CancellationToken cancellationToken
    )
    {
        var maximumDomRefreshAge = TimeSpan.FromMilliseconds(25);
        TimeSpan wait = LiveFrameStreamRenderer.CalculateSnapshotWait(
            TimeSpan.FromSeconds(1),
            maximumDomRefreshAge - TimeSpan.FromTicks(1),
            maximumDomRefreshAge
        );

        await Assert.That(wait).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task RenderAsync_ShouldRequestRefresh_WhenDomAgeCompletesBeforeLongCadence(
        CancellationToken cancellationToken
    )
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = cancellationToken;
        context.Response.Body = responseBody;
        int snapshotRenderCount = 0;

        await renderer.RenderAsync(
            context,
            "Live test",
            3_600,
            null,
            async (output, snapshotCancellationToken) =>
            {
                snapshotRenderCount++;
                await WriteUtf8Async(output, """<div>Snapshot content</div>""", snapshotCancellationToken);
            },
            renderOnReadingEvents: false,
            maximumDomRefreshAge: TimeSpan.FromMilliseconds(25)
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).Contains("""<meta http-equiv="refresh" content="0;url=/live/test/frame">""");
        await Assert.That(html).Contains("data-live-snapshot=\"1\"");
        await Assert.That(html).DoesNotContain("data-live-snapshot=\"2\"");
        await Assert.That(snapshotRenderCount).IsEqualTo(1);
    }

    [Test]
    public async Task RenderAsync_ShouldRequestRefresh_WhenSnapshotRenderFailsAfterFrameStarted(
        CancellationToken cancellationToken
    )
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.RequestAborted = cancellationToken;
        context.Response.Body = responseBody;
        bool pumpComplete = false;
        int snapshotRenderCount = 0;
        var pumpTask = Task.Run(
            async () =>
            {
                while (!Volatile.Read(ref pumpComplete) && !cancellationToken.IsCancellationRequested)
                {
                    readingEvents.Publish(CreateProcessedReading("target"));
                    await Task.Delay(1, cancellationToken);
                }
            },
            cancellationToken
        );

        try
        {
            await renderer.RenderAsync(
                context,
                "Live test",
                60,
                null,
                async (output, snapshotCancellationToken) =>
                {
                    snapshotRenderCount++;
                    if (snapshotRenderCount > 1)
                    {
                        throw new InvalidOperationException("Snapshot render failed.");
                    }

                    await WriteUtf8Async(output, """<div>Snapshot content</div>""", snapshotCancellationToken);
                }
            );
        }
        finally
        {
            Volatile.Write(ref pumpComplete, true);
            await pumpTask.WaitAsync(cancellationToken);
        }

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).Contains("""<meta http-equiv="refresh" content="0;url=/live/test/frame">""");
        await Assert.That(html).Contains("data-live-snapshot=\"1\"");
        await Assert.That(html).DoesNotContain("data-live-snapshot=\"2\"");
        await Assert.That(snapshotRenderCount).IsEqualTo(2);
    }

    [Test]
    public async Task RenderAsync_ShouldRequestRefresh_WhenInitialSnapshotRenderFails(
        CancellationToken cancellationToken
    )
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = CreateRenderer(readingEvents);
        await using var responseBody = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Path = "/live/test/frame";
        context.Request.QueryString = new QueryString("?range=custom");
        context.RequestAborted = cancellationToken;
        context.Response.Body = responseBody;
        int snapshotRenderCount = 0;

        await renderer.RenderAsync(
            context,
            "Live test",
            60,
            null,
            (output, snapshotCancellationToken) =>
            {
                snapshotRenderCount++;
                return ValueTask.FromException(new InvalidOperationException("Initial snapshot failed."));
            },
            renderOnReadingEvents: false
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert
            .That(html)
            .Contains("""<meta http-equiv="refresh" content="0;url=/live/test/frame?range=custom">""");
        await Assert.That(html).Contains("</html>");
        await Assert.That(html).DoesNotContain("<script>");
        await Assert.That(html).DoesNotContain("data-live-snapshot=");
        await Assert.That(snapshotRenderCount).IsEqualTo(1);
    }

    [Test]
    public async Task WaitForNextSnapshotAsync_ShouldIgnoreUnmatchedReadings_AndCompleteForMatchingReading(
        CancellationToken cancellationToken
    )
    {
        var channel = Channel.CreateUnbounded<ProcessedWeatherReading>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = true }
        );
        var unmatchedObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waitTask = LiveFrameStreamRenderer
            .WaitForNextSnapshotAsync(
                channel.Reader,
                TimeSpan.FromMinutes(5),
                reading =>
                {
                    if (reading.Endpoint.StationId == "other")
                    {
                        unmatchedObserved.TrySetResult();
                    }

                    return reading.Endpoint.StationId == "target";
                },
                cancellationToken
            )
            .AsTask();

        await channel.Writer.WriteAsync(CreateProcessedReading("other"), cancellationToken);
        using var unmatchedTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        unmatchedTimeout.CancelAfter(TimeSpan.FromSeconds(1));

        await unmatchedObserved.Task.WaitAsync(unmatchedTimeout.Token);
        await Assert.That(waitTask.IsCompleted).IsFalse();

        await channel.Writer.WriteAsync(CreateProcessedReading("target"), cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        await waitTask.WaitAsync(timeout.Token);
        await Assert.That(waitTask.IsCompletedSuccessfully).IsTrue();
    }

    [Test]
    public async Task WaitForNextSnapshotAsync_ShouldCompleteOnCadence_WhenNoMatchingReadingArrives(
        CancellationToken cancellationToken
    )
    {
        var channel = Channel.CreateUnbounded<ProcessedWeatherReading>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = true }
        );
        await channel.Writer.WriteAsync(CreateProcessedReading("other"), cancellationToken);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        await LiveFrameStreamRenderer.WaitForNextSnapshotAsync(
            channel.Reader,
            TimeSpan.FromMilliseconds(25),
            static reading => reading.Endpoint.StationId == "target",
            timeout.Token
        );
    }

    private static ProcessedWeatherReading CreateProcessedReading(string stationId) =>
        new(
            new SensorEndpoint(
                stationId,
                "loc",
                null,
                "123",
                "name",
                Bme680Hardware.PrimaryI2cAddress,
                SensorKind.Bme680
            ),
            DateTimeOffset.UtcNow,
            1,
            25.0,
            45.0,
            1013.25,
            50_000,
            12.2,
            10.3,
            47.9,
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            12.5
        );

    private static LiveFrameStreamRenderer CreateRenderer(WeatherReadingEventBus readingEvents) =>
        new(readingEvents, NullLogger<LiveFrameStreamRenderer>.Instance);

    private static ValueTask WriteUtf8Async(Stream output, string value, CancellationToken cancellationToken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        return output.WriteAsync(bytes, cancellationToken);
    }

    private sealed class ObservedWriteStream(string marker) : Stream
    {
        private readonly MemoryStream _inner = new();
        private readonly object _lock = new();
        private readonly TaskCompletionSource _markerWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task MarkerWritten => _markerWritten.Task;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length
        {
            get
            {
                lock (_lock)
                {
                    return _inner.Length;
                }
            }
        }

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public string GetText()
        {
            lock (_lock)
            {
                return Encoding.UTF8.GetString(_inner.ToArray());
            }
        }

        public override void Flush() { }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value)
        {
            lock (_lock)
            {
                _inner.SetLength(value);
            }
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            lock (_lock)
            {
                _inner.Write(buffer, offset, count);
                ObserveMarker();
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Write(buffer, offset, count);
            return Task.CompletedTask;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_lock)
            {
                _inner.Write(buffer.Span);
                ObserveMarker();
            }

            return ValueTask.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private void ObserveMarker()
        {
            if (!_markerWritten.Task.IsCompleted && Encoding.UTF8.GetString(_inner.ToArray()).Contains(marker))
            {
                _markerWritten.SetResult();
            }
        }
    }
}
