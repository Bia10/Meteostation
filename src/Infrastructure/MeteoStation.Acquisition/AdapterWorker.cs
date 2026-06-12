using System.Collections.Generic;
using System.Diagnostics.Metrics;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using MeteoStation.Pipeline;
using Microsoft.Extensions.Logging;

namespace MeteoStation.Acquisition;

public sealed class AdapterWorker : IAdapterWorker
{
    private readonly AdapterOptions _options;
    private readonly AcquisitionOptions _acquisition;
    private readonly TelemetryPipeline _pipeline;
    private readonly AdapterConcurrencyLimiter _limiter;
    private readonly IStatusStore _statusStore;
    private readonly IWeatherSensorFactory _sensorFactory;
    private readonly ILogger<AdapterWorker> _logger;
    private readonly IAdapterDevice _device;
    private readonly II2cWeatherSensor[] _sensors;
    private readonly long[] _sampleIndexes;
    private readonly int[] _consecutiveFailures;
    private readonly int _warmupSamples;

    private static readonly Meter Meter = new("MeteoStation");
    private static readonly Counter<long> ReadingsCounter = Meter.CreateCounter<long>("meteostation_readings_total");
    private static readonly Counter<long> ReadFailuresCounter = Meter.CreateCounter<long>(
        "meteostation_read_failures_total"
    );

    public AdapterWorker(
        AdapterOptions options,
        AcquisitionOptions acquisition,
        IAdapterDevice device,
        TelemetryPipeline pipeline,
        AdapterConcurrencyLimiter limiter,
        IStatusStore statusStore,
        IWeatherSensorFactory sensorFactory,
        ILogger<AdapterWorker> logger
    )
    {
        _options = options;
        _acquisition = acquisition;
        _device = device;
        _pipeline = pipeline;
        _limiter = limiter;
        _statusStore = statusStore;
        _sensorFactory = sensorFactory;
        _logger = logger;
        _device.I2cBusFrequencyKbps = options.I2cFrequencyKHz ?? acquisition.DefaultI2cFrequencyKHz;
        _sensors = CreateSensors(_device, options);
        _sampleIndexes = new long[_sensors.Length];
        _consecutiveFailures = new int[_sensors.Length];
        int periodMs = options.PeriodMs ?? acquisition.DefaultPeriodMs;
        _warmupSamples = Math.Max(1, acquisition.WarmupSeconds * 1000 / periodMs);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Scan both addresses on startup
        bool detected76 = _sensorFactory.TryDetect(_device, 0x76);
        bool detected77 = _sensorFactory.TryDetect(_device, 0x77);

        int detectedCount = (detected76 ? 1 : 0) + (detected77 ? 1 : 0);
        if (detectedCount == 0)
        {
            _logger.LogWarning("Scan found 0 sensors on adapter {Serial}", _options.Serial);
        }
        else if (detectedCount == 1)
        {
            byte addr = detected76 ? (byte)0x76 : (byte)0x77;
            _logger.LogInformation(
                "Scan found 1 sensor on adapter {Serial} at address 0x{Address:X2}",
                _options.Serial,
                addr
            );
        }
        else
        {
            _logger.LogInformation(
                "Scan found 2 sensors on adapter {Serial} at addresses 0x76 and 0x77",
                _options.Serial
            );
        }

        // Warn if a physically present sensor is not configured
        for (byte addr = 0x76; addr <= 0x77; addr++)
        {
            bool isDetected = addr == 0x76 ? detected76 : detected77;
            if (isDetected)
            {
                bool isConfigured = false;
                for (int j = 0; j < _sensors.Length; j++)
                {
                    if (_sensors[j].Endpoint.I2cAddress == addr)
                    {
                        isConfigured = true;
                        break;
                    }
                }
                if (!isConfigured)
                {
                    _logger.LogWarning(
                        "BME680 sensor detected at address 0x{Address:X2} on adapter {Serial} but it is not configured in appsettings.json",
                        addr,
                        _options.Serial
                    );
                }
            }
        }

        for (int i = 0; i < _sensors.Length; i++)
        {
            var sensor = _sensors[i];
            byte addr = sensor.Endpoint.I2cAddress;
            bool isDetected =
                addr == 0x76 ? detected76 : (addr == 0x77 ? detected77 : _sensorFactory.TryDetect(_device, addr));

            if (!isDetected)
            {
                _logger.LogWarning(
                    "Sensor {StationId} on adapter {Serial} address 0x{Address:X2} is not physically connected (scan failed)",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress
                );
                _consecutiveFailures[i] = 1;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: null,
                        LastErrorUtc: DateTimeOffset.UtcNow,
                        LastError: "Sensor not detected on I2C bus",
                        ConsecutiveFailures: 1,
                        State: SensorState.Offline
                    ),
                    cancellationToken
                );
                continue;
            }

            try
            {
                await sensor.InitializeAsync(cancellationToken);
                _logger.LogInformation(
                    "Sensor {StationId} initialized on adapter {Serial} address 0x{Address:X2}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress
                );

                _consecutiveFailures[i] = 0;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: DateTimeOffset.UtcNow,
                        LastErrorUtc: null,
                        LastError: null,
                        ConsecutiveFailures: 0,
                        State: SensorState.Healthy
                    ),
                    cancellationToken
                );
            }
            catch (System.IO.IOException ioEx)
            {
                _logger.LogWarning(
                    "Sensor {StationId} is not connected on adapter {Serial} address 0x{Address:X2}: {Message}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress,
                    ioEx.Message
                );

                _consecutiveFailures[i]++;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: null,
                        LastErrorUtc: DateTimeOffset.UtcNow,
                        LastError: ioEx.Message,
                        ConsecutiveFailures: _consecutiveFailures[i],
                        State: SensorState.Offline
                    ),
                    cancellationToken
                );
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unexpected error initializing sensor {StationId} on adapter {Serial} address 0x{Address:X2}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress
                );

                _consecutiveFailures[i]++;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: null,
                        LastErrorUtc: DateTimeOffset.UtcNow,
                        LastError: ex.Message,
                        ConsecutiveFailures: _consecutiveFailures[i],
                        State: SensorState.Offline
                    ),
                    cancellationToken
                );
            }
        }

        using var timer = new PeriodicTimer(
            TimeSpan.FromMilliseconds(_options.PeriodMs ?? _acquisition.DefaultPeriodMs)
        );

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            for (int i = 0; i < _sensors.Length; i++)
            {
                using var lease = await _limiter.EnterAsync(cancellationToken);
                await PollSensorAsync(i, cancellationToken);
            }
        }
    }

    private async ValueTask PollSensorAsync(int index, CancellationToken cancellationToken)
    {
        var sensor = _sensors[index];

        if (_consecutiveFailures[index] > 0)
        {
            bool isPresent = _sensorFactory.TryDetect(_device, sensor.Endpoint.I2cAddress);
            if (!isPresent)
            {
                _consecutiveFailures[index]++;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: null,
                        LastErrorUtc: DateTimeOffset.UtcNow,
                        LastError: "Sensor not detected on I2C bus",
                        ConsecutiveFailures: _consecutiveFailures[index],
                        State: SensorState.Offline
                    ),
                    cancellationToken
                );
                return;
            }

            try
            {
                await sensor.ReinitializeAsync(cancellationToken);
            }
            catch (Exception reinitEx)
            {
                _logger.LogWarning(
                    "Reinitialization failed for {StationId} on {Serial} after detection: {Message}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    reinitEx.Message
                );
                _consecutiveFailures[index]++;
                await _statusStore.UpsertAsync(
                    new SensorStatus(
                        sensor.Endpoint.StationId,
                        sensor.Endpoint.AdapterSerial,
                        sensor.Endpoint.I2cAddress,
                        LastSeenUtc: DateTimeOffset.UtcNow,
                        LastSuccessUtc: null,
                        LastErrorUtc: DateTimeOffset.UtcNow,
                        LastError: $"Reinitialization failed: {reinitEx.Message}",
                        ConsecutiveFailures: _consecutiveFailures[index],
                        State: SensorState.Offline
                    ),
                    cancellationToken
                );
                return;
            }
        }

        var result = await sensor.ReadAsync(cancellationToken);

        if (result.IsOk)
        {
            var raw = result.GetValue();
            long sampleIndex = ++_sampleIndexes[index];
            bool isWarmup = sampleIndex <= _warmupSamples;
            await _pipeline.ProcessAsync(sensor.Endpoint, raw, sampleIndex, isWarmup, cancellationToken);
            ReadingsCounter.Add(1, new KeyValuePair<string, object?>("station_id", sensor.Endpoint.StationId));

            _consecutiveFailures[index] = 0;
            await _statusStore.UpsertAsync(
                new SensorStatus(
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress,
                    LastSeenUtc: DateTimeOffset.UtcNow,
                    LastSuccessUtc: DateTimeOffset.UtcNow,
                    LastErrorUtc: null,
                    LastError: null,
                    ConsecutiveFailures: 0,
                    State: SensorState.Healthy
                ),
                cancellationToken
            );
        }
        else
        {
            var error = result.GetError();
            if (error.IsTransient)
            {
                _logger.LogWarning(
                    "Sensor {StationId} on {Serial} is not connected or failed to read: {Message}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    error.Message
                );
            }
            else
            {
                _logger.LogError(
                    "Unexpected error reading sensor {StationId} on {Serial}: {Message}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    error.Message
                );
            }

            ReadFailuresCounter.Add(
                1,
                new KeyValuePair<string, object?>("station_id", sensor.Endpoint.StationId),
                new KeyValuePair<string, object?>("error", error.Message)
            );

            _consecutiveFailures[index]++;
            await _statusStore.UpsertAsync(
                new SensorStatus(
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    sensor.Endpoint.I2cAddress,
                    LastSeenUtc: DateTimeOffset.UtcNow,
                    LastSuccessUtc: null,
                    LastErrorUtc: DateTimeOffset.UtcNow,
                    LastError: error.Message,
                    ConsecutiveFailures: _consecutiveFailures[index],
                    State: SensorState.Offline
                ),
                cancellationToken
            );

            try
            {
                await sensor.ReinitializeAsync(cancellationToken);
            }
            catch (Exception reinitEx)
            {
                _logger.LogDebug(
                    "Reinitialization failed for {StationId} on {Serial}: {Message}",
                    sensor.Endpoint.StationId,
                    sensor.Endpoint.AdapterSerial,
                    reinitEx.Message
                );
            }
        }
    }

    private II2cWeatherSensor[] CreateSensors(IAdapterDevice device, AdapterOptions options)
    {
        var sensors = new II2cWeatherSensor[options.Sensors.Length];
        for (int i = 0; i < sensors.Length; i++)
        {
            var config = options.Sensors[i];
            byte address = OptionsValidation.ParseI2cAddress(config.Address);
            var endpoint = new SensorEndpoint(
                config.StationId,
                config.Location,
                options.Serial,
                options.Name,
                address,
                SensorKind.Bme680
            );
            sensors[i] = _sensorFactory.CreateSensor(device, endpoint);
        }
        return sensors;
    }

    public async ValueTask DisposeAsync()
    {
        for (int i = 0; i < _sensors.Length; i++)
        {
            await _sensors[i].DisposeAsync();
        }
        _device.Dispose();
    }
}
