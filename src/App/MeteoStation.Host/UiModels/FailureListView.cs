namespace MeteoStation.Host.UiModels;

public sealed record FailureListView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string? StationId,
    string Range,
    string State,
    string? Category,
    string? Message,
    string? AdapterSerial,
    int Count,
    int Page,
    int TotalCount,
    int TotalPages,
    int FirstItemNumber,
    int LastItemNumber,
    FailureEventView[] Failures
)
{
    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;
}

public readonly record struct FailureEventView(
    long Id,
    DateTimeOffset ObservedAtUtc,
    string StationId,
    string DisplayName,
    string AdapterSerial,
    string AdapterDisplayName,
    string I2cAddress,
    string State,
    string StateClass,
    string Category,
    string Message,
    int ConsecutiveFailures,
    DateTimeOffset? LastSuccessUtc
);
