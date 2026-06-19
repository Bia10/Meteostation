using System.Text;
using System.Threading.Channels;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.Endpoints;
using MeteoStation.Pipeline;
using Microsoft.AspNetCore.Http;

namespace MeteoStation.Host.Tests;

public class LiveFrameStreamRendererTests
{
    [Test]
    public async Task RenderAsync_ShouldNotEmitMetaRefreshBeforeSnapshot(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = new LiveFrameStreamRenderer(readingEvents);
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
            snapshotCancellationToken =>
            {
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(100));
                return ValueTask.CompletedTask;
            }
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).DoesNotContain("http-equiv=\"refresh\"");
        await Assert.That(html).Contains(".live-snapshot-stream > .live-stream-item { display: block; }");
    }

    [Test]
    public async Task RenderAsync_ShouldIncludeSnapshotBodyInsideStreamItem(CancellationToken cancellationToken)
    {
        using var readingEvents = new WeatherReadingEventBus();
        var renderer = new LiveFrameStreamRenderer(readingEvents);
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
            async snapshotCancellationToken =>
            {
                await context.Response.WriteAsync(
                    """<div id="snapshot-body">Snapshot content</div>""",
                    snapshotCancellationToken
                );
                requestAbort.CancelAfter(TimeSpan.FromMilliseconds(100));
            }
        );

        string html = Encoding.UTF8.GetString(responseBody.ToArray());
        await Assert.That(html).Contains("""<section class="live-stream-item" data-live-snapshot="1">""");
        await Assert.That(html).Contains("""<div id="snapshot-body">Snapshot content</div>""");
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
            new SensorEndpoint(stationId, "loc", null, "123", "name", 0x76, SensorKind.Bme680),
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
}
