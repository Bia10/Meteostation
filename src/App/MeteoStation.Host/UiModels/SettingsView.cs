using MeteoStation.Configuration;

namespace MeteoStation.Host.UiModels;

public sealed record SettingsView(
    DateTimeOffset GeneratedAtUtc,
    MeteoStationRuntimeSettings Settings,
    RuntimeAdapterSettings[] Adapters,
    IReadOnlyList<uint> SupportedI2cRatesKHz,
    string? Notice,
    string[] Errors,
    int RestartedAdapters
);
