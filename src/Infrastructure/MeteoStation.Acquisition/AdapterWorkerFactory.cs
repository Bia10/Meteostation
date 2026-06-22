using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Pipeline;
using Microsoft.Extensions.Logging;

namespace MeteoStation.Acquisition;

public sealed class AdapterWorkerFactory : IAdapterWorkerFactory
{
    private readonly IMeteoStationSettings _settings;
    private readonly ITelemetryPipeline _pipeline;
    private readonly AdapterConcurrencyLimiter _limiter;
    private readonly IStatusStore _statusStore;
    private readonly IWeatherSensorFactory _sensorFactory;
    private readonly ILoggerFactory _loggerFactory;

    public AdapterWorkerFactory(
        IMeteoStationSettings settings,
        ITelemetryPipeline pipeline,
        AdapterConcurrencyLimiter limiter,
        IStatusStore statusStore,
        IWeatherSensorFactory sensorFactory,
        ILoggerFactory loggerFactory
    )
    {
        _settings = settings;
        _pipeline = pipeline;
        _limiter = limiter;
        _statusStore = statusStore;
        _sensorFactory = sensorFactory;
        _loggerFactory = loggerFactory;
    }

    public IAdapterWorker Create(AdapterOptions options, IAdapterDevice device)
    {
        return new AdapterWorker(
            options,
            MeteoStationRuntimeSettings.Clone(_settings.Current.Acquisition),
            device,
            _pipeline,
            _limiter,
            _statusStore,
            _sensorFactory,
            _loggerFactory.CreateLogger<AdapterWorker>()
        );
    }
}
