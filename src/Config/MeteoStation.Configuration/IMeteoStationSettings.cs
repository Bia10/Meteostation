namespace MeteoStation.Configuration;

public interface IMeteoStationSettings
{
    MeteoStationRuntimeSettings Current { get; }
    DateTimeOffset UpdatedAtUtc { get; }
    ValueTask InitializeAsync(CancellationToken cancellationToken);
    ValueTask<MeteoStationRuntimeSettings> LoadAsync(CancellationToken cancellationToken);
    ValueTask ApplyAsync(MeteoStationRuntimeSettings settings, CancellationToken cancellationToken);
}
