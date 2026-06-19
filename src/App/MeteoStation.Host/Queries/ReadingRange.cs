namespace MeteoStation.Host.Queries;

internal readonly record struct ReadingRangeSelection(TimeSpan Span, string Label);

internal static class ReadingRange
{
    public static ReadingRangeSelection Normalize(string? range) =>
        range switch
        {
            "1h" => new(TimeSpan.FromHours(1), "1h"),
            "7d" => new(TimeSpan.FromDays(7), "7d"),
            _ => new(TimeSpan.FromHours(24), "24h"),
        };

    public static int GetChartQueryLimit(string rangeLabel) =>
        rangeLabel switch
        {
            "1h" => 3_600,
            "7d" => 12_000,
            _ => 7_200,
        };
}
