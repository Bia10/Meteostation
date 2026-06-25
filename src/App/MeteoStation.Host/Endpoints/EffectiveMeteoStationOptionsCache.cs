using MeteoStation.Acquisition;
using MeteoStation.Configuration;

namespace MeteoStation.Host.Endpoints;

internal sealed class EffectiveMeteoStationOptionsCache(
    MeteoStationOptions startupOptions,
    IMeteoStationSettings settings,
    AdapterFleetService fleet
)
{
    private readonly Lock _lock = new();
    private DateTimeOffset _settingsUpdatedAtUtc;
    private long _fleetOptionsRevision = -1;
    private MeteoStationOptions? _cachedOptions;

    public async ValueTask<MeteoStationOptions> GetAsync(CancellationToken cancellationToken)
    {
        await settings.InitializeAsync(cancellationToken);

        DateTimeOffset settingsUpdatedAtUtc = settings.UpdatedAtUtc;
        long fleetOptionsRevision = fleet.EffectiveOptionsRevision;
        lock (_lock)
        {
            if (
                _cachedOptions is not null
                && _settingsUpdatedAtUtc == settingsUpdatedAtUtc
                && _fleetOptionsRevision == fleetOptionsRevision
            )
            {
                return _cachedOptions;
            }
        }

        var effectiveOptions = fleet.GetEffectiveOptions(settings.Current.ApplyTo(startupOptions));
        lock (_lock)
        {
            _settingsUpdatedAtUtc = settingsUpdatedAtUtc;
            _fleetOptionsRevision = fleetOptionsRevision;
            _cachedOptions = effectiveOptions;
        }

        return effectiveOptions;
    }
}
