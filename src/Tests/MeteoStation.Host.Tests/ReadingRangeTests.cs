using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class ReadingRangeTests
{
    [Test]
    public async Task Normalize_ShouldKeepSupportedRanges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var oneHour = ReadingRange.Normalize("1h");
        var oneDay = ReadingRange.Normalize("24h");
        var sevenDays = ReadingRange.Normalize("7d");

        await Assert.That(oneHour.Span).IsEqualTo(TimeSpan.FromHours(1));
        await Assert.That(oneHour.Label).IsEqualTo("1h");
        await Assert.That(oneDay.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(oneDay.Label).IsEqualTo("24h");
        await Assert.That(sevenDays.Span).IsEqualTo(TimeSpan.FromDays(7));
        await Assert.That(sevenDays.Label).IsEqualTo("7d");
    }

    [Test]
    public async Task Normalize_ShouldDefaultMalformedRangesToTwentyFourHours(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var missing = ReadingRange.Normalize(null);
        var malformed = ReadingRange.Normalize("forever");

        await Assert.That(missing.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(missing.Label).IsEqualTo("24h");
        await Assert.That(malformed.Span).IsEqualTo(TimeSpan.FromHours(24));
        await Assert.That(malformed.Label).IsEqualTo("24h");
    }

    [Test]
    public async Task GetChartQueryLimit_ShouldUseRangeSpecificCaps(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await Assert.That(ReadingRange.GetChartQueryLimit("1h")).IsEqualTo(3_600);
        await Assert.That(ReadingRange.GetChartQueryLimit("24h")).IsEqualTo(7_200);
        await Assert.That(ReadingRange.GetChartQueryLimit("7d")).IsEqualTo(12_000);
        await Assert.That(ReadingRange.GetChartQueryLimit("unexpected")).IsEqualTo(7_200);
    }
}
