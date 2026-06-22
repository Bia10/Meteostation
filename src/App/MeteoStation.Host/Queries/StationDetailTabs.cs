namespace MeteoStation.Host.Queries;

internal static class StationDetailTabs
{
    public const string Charts = "charts";
    public const string Details = "details";
    public const string Moisture = "moisture";
    public const string Atmosphere = "atmosphere";
    public const string Air = "air";
    public const string Analytics = "analytics";

    public static string Normalize(string? tab) =>
        tab switch
        {
            Details => Details,
            Moisture => Moisture,
            Atmosphere => Atmosphere,
            Air => Air,
            Analytics => Analytics,
            _ => Charts,
        };

    public static bool RequiresRangeRows(string normalizedTab) => normalizedTab is Atmosphere or Air or Analytics;

    public static bool SupportsReadingTriggeredRefresh(string normalizedTab) => normalizedTab is Details or Moisture;
}
