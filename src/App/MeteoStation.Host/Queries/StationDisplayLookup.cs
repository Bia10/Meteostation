using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Host.Queries;

public readonly record struct StationDisplayNames(string StationName, string SensorName, string AdapterName);

public static class StationDisplayLookup
{
    public static Dictionary<string, StationDisplayNames> Create(ProcessedWeatherReading[] latest)
    {
        var displayNamesByStationId = new Dictionary<string, StationDisplayNames>(
            latest.Length,
            StringComparer.OrdinalIgnoreCase
        );

        for (int readingIndex = 0; readingIndex < latest.Length; readingIndex++)
        {
            var endpoint = latest[readingIndex].Endpoint;
            string adapterDisplayName = MeteoFormatter.FormatAdapterDisplayName(
                endpoint.AdapterName,
                endpoint.AdapterSerial
            );
            string sensorDisplayName = MeteoFormatter.FormatSensorDisplayName(endpoint.Location, endpoint.StationId);
            displayNamesByStationId[endpoint.StationId] = new(
                $"{adapterDisplayName} / {sensorDisplayName}",
                sensorDisplayName,
                adapterDisplayName
            );
        }

        return displayNamesByStationId;
    }

    public static StationDisplayNames Resolve(
        IReadOnlyDictionary<string, StationDisplayNames> displayNamesByStationId,
        string stationId,
        string? adapterSerial = null
    ) =>
        displayNamesByStationId.TryGetValue(stationId, out var displayNames)
            ? displayNames
            : CreateFallback(stationId, adapterSerial);

    public static StationDisplayNames Resolve(string stationId, string? adapterSerial = null) =>
        CreateFallback(stationId, adapterSerial);

    private static StationDisplayNames CreateFallback(string stationId, string? adapterSerial)
    {
        string sensorDisplayName = MeteoFormatter.FormatSensorDisplayName(null, stationId);
        string adapterDisplayName = string.IsNullOrWhiteSpace(adapterSerial)
            ? string.Empty
            : MeteoFormatter.FormatAdapterDisplayName(adapterSerial, adapterSerial);
        string stationDisplayName = string.IsNullOrWhiteSpace(adapterDisplayName)
            ? sensorDisplayName
            : $"{adapterDisplayName} / {sensorDisplayName}";

        return new(stationDisplayName, sensorDisplayName, adapterDisplayName);
    }
}
