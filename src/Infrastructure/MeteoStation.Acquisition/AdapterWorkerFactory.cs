using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Pipeline;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition;

public sealed class AdapterWorkerFactory : IAdapterWorkerFactory
{
    private readonly IOptions<AcquisitionOptions> _acquisition;
    private readonly TelemetryPipeline _pipeline;
    private readonly AdapterConcurrencyLimiter _limiter;
    private readonly IStatusStore _statusStore;
    private readonly IWeatherSensorFactory _sensorFactory;
    private readonly ILoggerFactory _loggerFactory;

    public AdapterWorkerFactory(
        IOptions<AcquisitionOptions> acquisition,
        TelemetryPipeline pipeline,
        AdapterConcurrencyLimiter limiter,
        IStatusStore statusStore,
        IWeatherSensorFactory sensorFactory,
        ILoggerFactory loggerFactory
    )
    {
        _acquisition = acquisition;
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
            _acquisition.Value,
            device,
            _pipeline,
            _limiter,
            _statusStore,
            _sensorFactory,
            _loggerFactory.CreateLogger<AdapterWorker>()
        );
    }
}
