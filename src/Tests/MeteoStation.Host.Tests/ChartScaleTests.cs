using System.Globalization;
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
    public async Task Normalize_ShouldSupportStableAndAutoTimeScale(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var defaultTimeScale = ChartTimeScale.Normalize(null);
        var autoTimeScale = ChartTimeScale.Normalize("auto");
        var malformedTimeScale = ChartTimeScale.Normalize("squint");

        await Assert.That(defaultTimeScale.Mode).IsEqualTo(ChartTimeScale.Stable);
        await Assert.That(autoTimeScale.Mode).IsEqualTo(ChartTimeScale.Auto);
        await Assert.That(malformedTimeScale.Mode).IsEqualTo(ChartTimeScale.Stable);
    }

    [Test]
    public async Task TimeScaleViews_ShouldDescribeFullWindowAndFittedModes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(ChartTimeScale.TimeScaleViews[0].Scale).IsEqualTo(ChartTimeScale.Stable);
        await Assert.That(ChartTimeScale.TimeScaleViews[0].Label).IsEqualTo("Full Range");
        await Assert.That(ChartTimeScale.TimeScaleViews[1].Scale).IsEqualTo(ChartTimeScale.Auto);
        await Assert.That(ChartTimeScale.TimeScaleViews[1].Label).IsEqualTo("Fit Data");
        await Assert.That(ChartTimeScale.GetDisplayName(ChartTimeScale.Stable)).IsEqualTo("full range");
        await Assert.That(ChartTimeScale.GetDisplayName(ChartTimeScale.Auto)).IsEqualTo("fit to data");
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

        await Assert.That(stableSvg).Contains("stable scale 27°C-29°C");
        await Assert.That(autoSvg).Contains("auto scale 26.5°C-28.5°C");
        await Assert.That(customSvg).Contains("custom scale 20°C-35°C");
    }

    [Test]
    public async Task Render_ShouldKeepAutoTemperatureAxisStableAcrossSmallRangeChanges(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] calmRows = [CreateReading(29.1, 0), CreateReading(29.2, 1), CreateReading(29.25, 2)];
        ProcessedWeatherReading[] highRows = [CreateReading(29.1, 0), CreateReading(29.2, 1), CreateReading(30.0, 2)];

        string calmSvg = SvgChartRenderer.Render(
            "temperature",
            calmRows,
            "50m",
            ChartScale.Normalize("auto", null, null)
        );
        string highSvg = SvgChartRenderer.Render(
            "temperature",
            highRows,
            "50m",
            ChartScale.Normalize("auto", null, null)
        );

        await Assert.That(calmSvg).Contains("auto scale 28.5°C-30.5°C");
        await Assert.That(highSvg).Contains("auto scale 28.5°C-30.5°C");
    }

    [Test]
    public async Task Render_ShouldKeepStableTemperatureAxisTightAcrossSmallOverruns(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] rows = [CreateReading(29.1, 0), CreateReading(30.06, 30)];

        string svg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("stable scale 29°C-31°C");
    }

    [Test]
    public async Task Render_ShouldKeepStableTemperatureAxisInsideMetricBucket(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ProcessedWeatherReading[] rows = [CreateReading(29.1, 0), CreateReading(29.9, 30)];

        string svg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("stable scale 29°C-30°C");
    }

    [Test]
    public async Task Render_ShouldIncludeWarmupPhysicalSamples(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var start = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(29.1, start),
            CreateReading(29.2, start.AddMinutes(1), ReadingQuality.Warmup, isWarmup: true),
        ];

        string svg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("stable scale 29°C-30°C");
        await Assert.That(svg).Contains("current 29.2°C");
    }

    [Test]
    public async Task Render_ShouldSkipSuspiciousSamples(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var start = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(29.1, start),
            CreateReading(50.0, start.AddMinutes(1), ReadingQuality.Suspicious, isWarmup: false),
            CreateReading(29.2, start.AddMinutes(2)),
        ];

        string svg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("stable scale 29°C-30°C");
        await Assert.That(svg).Contains("current 29.2°C");
        await Assert.That(svg.Contains("50°C", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Render_ShouldSkipWarmupGasSamples(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var start = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(29.1, start, gasResistanceOhms: 50_000.0),
            CreateReading(
                29.2,
                start.AddMinutes(1),
                ReadingQuality.Warmup,
                isWarmup: true,
                gasResistanceOhms: 10_000.0
            ),
        ];

        string svg = SvgChartRenderer.Render("gas", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("current 50000Ω");
        await Assert.That(svg.Contains("10000Ω", StringComparison.Ordinal)).IsFalse();
    }

    [Test]
    public async Task Render_ShouldDampenIsolatedMeteorologySpikes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var start = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(29.1, start),
            CreateReading(33.0, start.AddMinutes(1)),
            CreateReading(29.2, start.AddMinutes(2)),
        ];

        string svg = SvgChartRenderer.Render("temperature", rows, "1h", ChartScale.Normalize("stable", null, null));

        await Assert.That(svg).Contains("stable scale 29°C-30°C");
        await Assert.That(svg.Contains("33°C", StringComparison.Ordinal)).IsFalse();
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
            axisEnd,
            TimeZoneInfo.Utc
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
            axisEnd,
            TimeZoneInfo.Utc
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
            axisEnd,
            TimeZoneInfo.Utc
        );

        await Assert.That(svg).Contains(">Jun 14</text>");
        await Assert.That(svg).Contains(">Jun 16</text>");
        await Assert.That(svg).Contains(">Jun 18</text>");
        await Assert.That(svg).Contains(">Jun 20</text>");
    }

    [Test]
    public async Task Render_ShouldUseProvidedHostTimeZoneForTimeAxis(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        TimeZoneInfo hostTimeZone = TimeZoneInfo.CreateCustomTimeZone(
            "Host +02",
            TimeSpan.FromHours(2),
            "Host +02",
            "Host +02"
        );
        var axisStart = new DateTimeOffset(2026, 6, 19, 9, 0, 0, TimeSpan.Zero);
        var axisEnd = new DateTimeOffset(2026, 6, 19, 11, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows = [CreateReading(27.2, axisStart), CreateReading(28.1, axisEnd)];

        string svg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "2h",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd,
            hostTimeZone
        );

        await Assert.That(svg).Contains(">Host time (UTC+02:00)</text>");
        await Assert.That(svg.Contains(">Time (UTC)</text>", StringComparison.Ordinal)).IsFalse();
        await Assert.That(svg).Contains(">11:00</text>");
        await Assert.That(svg).Contains(">13:00</text>");
    }

    [Test]
    public async Task Render_ShouldSplitLineAcrossSamplingGaps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var axisStart = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero);
        var axisEnd = axisStart.AddMinutes(1);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(27.2, axisStart),
            CreateReading(27.3, axisStart.AddSeconds(1)),
            CreateReading(28.0, axisStart.AddSeconds(40)),
            CreateReading(28.1, axisStart.AddSeconds(41)),
        ];

        string svg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "1m",
            ChartScale.Normalize("auto", null, null),
            axisStart,
            axisEnd,
            TimeZoneInfo.Utc,
            ChartTimeScale.Normalize("stable")
        );

        await Assert.That(CountOccurrences(svg, "<polyline points=\"")).IsEqualTo(2);
        await Assert.That(CountOccurrences(svg, "<polygon points=\"")).IsEqualTo(0);
        await Assert.That(svg).Contains("gradientUnits=\"userSpaceOnUse\"");
    }

    [Test]
    public async Task Render_ShouldFitTimeAxisToDataWhenTimeScaleIsAuto(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var axisStart = new DateTimeOffset(2026, 6, 19, 9, 0, 0, TimeSpan.Zero);
        var axisEnd = new DateTimeOffset(2026, 6, 19, 11, 0, 0, TimeSpan.Zero);
        ProcessedWeatherReading[] rows =
        [
            CreateReading(27.2, new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero)),
            CreateReading(28.1, new DateTimeOffset(2026, 6, 19, 10, 1, 0, TimeSpan.Zero)),
        ];

        string stableSvg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "2h",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd,
            TimeZoneInfo.Utc,
            ChartTimeScale.Normalize("stable")
        );
        string fitSvg = SvgChartRenderer.Render(
            "temperature",
            rows,
            "2h",
            ChartScale.Normalize("stable", null, null),
            axisStart,
            axisEnd,
            TimeZoneInfo.Utc,
            ChartTimeScale.Normalize("auto")
        );

        await Assert.That(stableSvg).Contains("full range");
        await Assert.That(fitSvg).Contains("fit to data");
        await Assert.That(ExtractFirstPolylineX(stableSvg)).IsGreaterThan(550.0);
        await Assert.That(ExtractFirstPolylineX(fitSvg)).IsLessThan(250.0);
    }

    private static ProcessedWeatherReading CreateReading(double temperatureC, int minutes)
    {
        var observedAt = new DateTimeOffset(2026, 6, 19, 10, 0, 0, TimeSpan.Zero).AddMinutes(minutes);
        return CreateReading(temperatureC, observedAt);
    }

    private static ProcessedWeatherReading CreateReading(double temperatureC, DateTimeOffset observedAt)
    {
        return CreateReading(temperatureC, observedAt, ReadingQuality.Good, isWarmup: false);
    }

    private static ProcessedWeatherReading CreateReading(
        double temperatureC,
        DateTimeOffset observedAt,
        ReadingQuality quality = ReadingQuality.Good,
        bool isWarmup = false,
        double gasResistanceOhms = 50_000.0,
        double gasScorePercent = 85.0
    )
    {
        var endpoint = new SensorEndpoint(
            "station1",
            "lab",
            null,
            "adapter1",
            "adapter",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );
        const ReadingFieldFlags Fields =
            ReadingFieldFlags.Temperature
            | ReadingFieldFlags.Humidity
            | ReadingFieldFlags.Pressure
            | ReadingFieldFlags.GasResistance;

        return new ProcessedWeatherReading(
            endpoint,
            observedAt,
            (int)observedAt.TimeOfDay.TotalMinutes,
            temperatureC,
            45.0,
            1013.25,
            gasResistanceOhms,
            11.0,
            9.5,
            gasScorePercent,
            null,
            Fields,
            quality,
            isWarmup,
            2.0
        );
    }

    private static int CountOccurrences(string value, string fragment)
    {
        int count = 0;
        int index = 0;
        while ((index = value.IndexOf(fragment, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += fragment.Length;
        }

        return count;
    }

    private static double ExtractFirstPolylineX(string svg)
    {
        const string Marker = "<polyline points=\"";
        int markerIndex = svg.IndexOf(Marker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            return double.NaN;
        }

        int start = markerIndex + Marker.Length;
        int commaIndex = svg.IndexOf(',', start);
        return double.Parse(svg[start..commaIndex], CultureInfo.InvariantCulture);
    }
}
