namespace MeteoStation.Host.Queries;

internal readonly record struct ReadingRangeSelection(TimeSpan Span, string Label);

public readonly record struct ReadingRangeOption(string Label, string DisplayName);

internal static class ReadingRange
{
    private static readonly ReadingRangeOption[] FilterOptionDefinitions =
    [
        new("1h", "1 hour"),
        new("1d", "1 day"),
        new("7d", "7 days"),
    ];

    public static IReadOnlyList<ReadingRangeOption> FilterOptions { get; } = Array.AsReadOnly(FilterOptionDefinitions);

    public static ReadingRangeSelection Normalize(string? range)
    {
        ReadOnlySpan<char> value = range.AsSpan().Trim();
        if (
            value.Equals("5m", StringComparison.OrdinalIgnoreCase)
            || value.Equals("5min", StringComparison.OrdinalIgnoreCase)
        )
        {
            return new ReadingRangeSelection(TimeSpan.FromMinutes(5), "5m");
        }

        if (value.Equals("1h", StringComparison.OrdinalIgnoreCase))
        {
            return new ReadingRangeSelection(TimeSpan.FromHours(1), "1h");
        }

        if (value.Equals("7d", StringComparison.OrdinalIgnoreCase))
        {
            return new ReadingRangeSelection(TimeSpan.FromDays(7), "7d");
        }

        return new ReadingRangeSelection(TimeSpan.FromDays(1), "1d");
    }

    public static int GetChartQueryLimit(string rangeLabel) =>
        rangeLabel switch
        {
            "5m" => 600,
            "1h" => 3_600,
            "1d" or "24h" => 7_200,
            "7d" => 12_000,
            _ => 7_200,
        };
}
