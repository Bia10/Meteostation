using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.Endpoints;
using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class ChartScaleTests
{
    [Test]
    public async Task Normalize_ShouldSupportStableAutoAndCustom(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var defaultScale = ChartScale.Normalize(null, null, null);
        var autoScale = ChartScale.Normalize("auto", null, null);
        var customScale = ChartScale.Normalize("custom", "20", "35.5");

        await Assert.That(defaultScale.Mode).IsEqualTo(ChartScale.Stable);
        await Assert.That(defaultScale.Minimum).IsNull();
        await Assert.That(defaultScale.Maximum).IsNull();
        await Assert.That(autoScale.Mode).IsEqualTo(ChartScale.Auto);
        await Assert.That(customScale.Mode).IsEqualTo(ChartScale.Custom);
        await Assert.That(customScale.Minimum).IsEqualTo(20.0);
        await Assert.That(customScale.Maximum).IsEqualTo(35.5);
    }

    [Test]
    public async Task Normalize_ShouldRejectInvalidCustomBounds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reversed = ChartScale.Normalize("custom", "35", "20");
        var malformed = ChartScale.Normalize("custom", "cold", "hot");

        await Assert.That(reversed.Mode).IsEqualTo(ChartScale.Stable);
        await Assert.That(reversed.Minimum).IsNull();
        await Assert.That(reversed.Maximum).IsNull();
        await Assert.That(malformed.Mode).IsEqualTo(ChartScale.Stable);
        await Assert.That(malformed.Minimum).IsNull();
        await Assert.That(malformed.Maximum).IsNull();
    }

    [Test]
    public async Task Render_ShouldApplySelectedScale(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] rows = [CreateReading(27.2, 0), CreateReading(28.1, 30)];

        string stableSvg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "1h",
            ChartScale.Normalize("stable", null, null)
        );
        string autoSvg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("auto", null, null));
        string customSvg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "1h",
            ChartScale.Normalize("custom", "20", "35")
        );

        await Assert.That(stableSvg).Contains("stable scale 25°C-30°C");
        await Assert.That(autoSvg).Contains("auto scale 27.2°C-28.2°C");
        await Assert.That(customSvg).Contains("custom scale 20°C-35°C");
    }

    [Test]
    public async Task Render_ShouldUseSelectedTimeAxisBounds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] rows = [CreateReading(27.2, 0), CreateReading(28.1, 30)];
        var axisStart = new DateTimeOffset(2026, 6, 19, 9, 0, 0, TimeSpan.Zero);
        var axisEnd = new DateTimeOffset(2026, 6, 19, 11, 0, 0, TimeSpan.Zero);

        string svg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "2h",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd
        );

        await Assert.That(svg).Contains(">09:00</text>");
        await Assert.That(svg).Contains(">11:00</text>");
    }

    [Test]
    public async Task Render_ShouldShowSecondsForTinyTimeAxisSpans(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var axisStart = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        var axisEnd = new DateTimeOffset(2026, 6, 19, 10, 1, 30, TimeSpan.Zero);
        ProcessedWeatherReading[] rows = [CreateReading(27.2, axisStart), CreateReading(28.1, axisEnd)];

        string svg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "0.001d",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd
        );

        await Assert.That(svg).Contains(">10:00:00</text>");
        await Assert.That(svg).Contains(">10:00:30</text>");
        await Assert.That(svg).Contains(">10:01:00</text>");
        await Assert.That(svg).Contains(">10:01:30</text>");
    }

    [Test]
    public async Task Render_ShouldIncludeDatesForLongTimeAxisSpans(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var axisStart = new DateTimeOffset(2026, 6, 13, 5, 31, 0, TimeSpan.Zero);
        var axisEnd = new DateTimeOffset(2026, 6, 20, 5, 31, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows = [CreateReading(27.2, axisStart), CreateReading(28.1, axisEnd)];

        string svg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "7d",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd
        );

        await Assert.That(svg).Contains(">Jun 14</text>");
        await Assert.That(svg).Contains(">Jun 16</text>");
        await Assert.That(svg).Contains(">Jun 18</text>");
        await Assert.That(svg).Contains(">Jun 20</text>");
    }

    private static ProcessedWeatherReading CreateReading(double temperatureC, int minutes)
    {
        var observedAt = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero).AddMinutes(minutes);
        return CreateReading(temperatureC, observedAt);
    }

    private static ProcessedWeatherReading CreateReading(double temperatureC, DateTimeOffset observedAt)
    {
        var endpoint = new SensorEndpoint("station1", "lab", null, "adapter1", "adapter", 0x76, SensorKind.Bme680);

        return new ProcessedWeatherReading(
            endpoint,
            observedAt,
            (int)observedAt.TimeOfDay.TotalMinutes,
            temperatureC,
            45.0,
            1013.25,
            50_000.0,
            11.0,
            9.5,
            85.0,
            null,
            ReadingFieldFlags.Temperature,
            ReadingQuality.Good,
            false,
            2.0
        );
    }
}
