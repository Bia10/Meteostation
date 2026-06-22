namespace MeteoStation.Host.UiModels;

public sealed record AlertListView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string? StationId,
    string Range,
    string Severity,
    string? RuleName,
    string? Message,
    int Count,
    int Page,
    int TotalCount,
    int TotalPages,
    int FirstItemNumber,
    int LastItemNumber,
    AlertView[] Alerts
)
{
    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;
}
