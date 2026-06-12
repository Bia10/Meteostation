using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Abstractions.Hardware;

public interface II2cWeatherSensor : IAsyncDisposable
{
    SensorEndpoint Endpoint { get; }

    ValueTask InitializeAsync(CancellationToken cancellationToken);

    ValueTask<ValueResult<RawBme680Reading, SensorReadError>> ReadAsync(CancellationToken cancellationToken);

    ValueTask ReinitializeAsync(CancellationToken cancellationToken);
}
