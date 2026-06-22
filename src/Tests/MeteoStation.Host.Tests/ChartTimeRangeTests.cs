using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class ChartTimeRangeTests
{
    [Test]
    public async Task Normalize_ShouldKeepPresetRanges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fiveMinutes = ChartTimeRange.Normalize("5m", null, null);
        var oneHour = ChartTimeRange.Normalize("1h", null, null);
        var oneDay = ChartTimeRange.Normalize("1d", null, null);
        var legacyOneDay = ChartTimeRange.Normalize("24h", null, null);
        var sevenDays = ChartTimeRange.Normalize("7d", null, null);

        await Assert.That(fiveMinutes.Span).IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(fiveMinutes.Label).IsEqualTo("5m");
        await Assert.That(fiveMinutes.Range).IsEqualTo("5m");
        await Assert.That(oneHour.Span).IsEqualTo(TimeSpan.FromHours(1));
        await Assert.That(oneHour.Label).IsEqualTo("1h");
        await Assert.That(oneHour.Range).IsEqualTo("1h");
        await Assert.That(oneDay.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(oneDay.Label).IsEqualTo("1d");
        await Assert.That(oneDay.Range).IsEqualTo("1d");
        await Assert.That(legacyOneDay.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(legacyOneDay.Label).IsEqualTo("1d");
        await Assert.That(legacyOneDay.Range).IsEqualTo("1d");
        await Assert.That(sevenDays.Span).IsEqualTo(TimeSpan.FromDays(7));
        await Assert.That(sevenDays.Label).IsEqualTo("7d");
    }

    [Test]
    public async Task Normalize_ShouldSupportCustomRollingRanges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var minutes = ChartTimeRange.Normalize("custom", "90", "m");
        var hours = ChartTimeRange.Normalize("custom", "6", "hours");
        var days = ChartTimeRange.Normalize("custom", "2", "d");
        var fractionalDay = ChartTimeRange.Normalize("custom", "0.001", "d");

        await Assert.That(minutes.Span).IsEqualTo(TimeSpan.FromMinutes(90));
        await Assert.That(minutes.Label).IsEqualTo("90m");
        await Assert.That(minutes.Range).IsEqualTo(ChartTimeRange.Custom);
        await Assert.That(hours.Span).IsEqualTo(TimeSpan.FromHours(6));
        await Assert.That(hours.Label).IsEqualTo("6h");
        await Assert.That(days.Span).IsEqualTo(TimeSpan.FromDays(2));
        await Assert.That(days.Label).IsEqualTo("2d");
        await Assert.That(fractionalDay.Span).IsEqualTo(TimeSpan.FromMinutes(1.44));
        await Assert.That(fractionalDay.Label).IsEqualTo("1.44m");
        await Assert.That(fractionalDay.TimeAmount).IsEqualTo("0.001");
        await Assert.That(fractionalDay.TimeUnit).IsEqualTo("d");
    }

    [Test]
    public async Task Normalize_ShouldDefaultInvalidCustomRangesToTwentyFourHours(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var malformed = ChartTimeRange.Normalize("custom", "soon", "h");
        var missingUnit = ChartTimeRange.Normalize("custom", "6", null);

        await Assert.That(malformed.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(malformed.Label).IsEqualTo("1d");
        await Assert.That(malformed.Range).IsEqualTo("1d");
        await Assert.That(missingUnit.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(missingUnit.Label).IsEqualTo("1d");
    }

    [Test]
    public async Task Normalize_ShouldClampCustomRangesToSevenDays(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var oversized = ChartTimeRange.Normalize("custom", "14", "d");

        await Assert.That(oversized.Span).IsEqualTo(TimeSpan.FromDays(7));
        await Assert.That(oversized.Label).IsEqualTo("7d");
        await Assert.That(oversized.Range).IsEqualTo(ChartTimeRange.Custom);
        await Assert.That(oversized.TimeAmount).IsEqualTo("7");
        await Assert.That(oversized.TimeUnit).IsEqualTo("d");
    }

    [Test]
    public async Task GetChartQueryLimit_ShouldUseSpanCaps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(ChartTimeRange.GetChartQueryLimit(ChartTimeRange.Normalize("5m", null, null))).IsEqualTo(600);
        await Assert
            .That(ChartTimeRange.GetChartQueryLimit(ChartTimeRange.Normalize("custom", "45", "m")))
            .IsEqualTo(3_600);
        await Assert
            .That(ChartTimeRange.GetChartQueryLimit(ChartTimeRange.Normalize("custom", "6", "h")))
            .IsEqualTo(7_200);
        await Assert
            .That(ChartTimeRange.GetChartQueryLimit(ChartTimeRange.Normalize("custom", "2", "d")))
            .IsEqualTo(12_000);
    }
}
