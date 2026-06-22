namespace MeteoStation.Host.UiModels;

public sealed record HistoryView(
    DateTimeOffset GeneratedAtUtc,
    bool TextGlowEnabled,
    string? StationId,
    string Range,
    string Quality,
    int Count,
    int Page,
    int TotalCount,
    int TotalPages,
    int FirstItemNumber,
    int LastItemNumber,
    double? MinTemperatureC,
    double? MaxTemperatureC,
    double? MinHumidityPercent,
    double? MaxHumidityPercent,
    double? MinPressureHPa,
    double? MaxPressureHPa,
    double? MinGasResistanceOhms,
    double? MaxGasResistanceOhms,
    StationLatestView[] Readings
)
{
    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;
}
