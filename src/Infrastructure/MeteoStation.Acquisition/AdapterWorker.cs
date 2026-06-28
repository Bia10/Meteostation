using System.Collections.Generic;
using System.Diagnostics;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Observability;
using MeteoStation.Pipeline;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace MeteoStation.Acquisition;

public sealed class AdapterWorker : IAdapterWorker
{
    private readonly AdapterOptions _options;
    private readonly AcquisitionOptions _acquisition;
    private readonly ITelemetryPipeline _pipeline;
    private readonly AdapterConcurrencyLimiter _limiter;
    private readonly IStatusStore _statusStore;
    private readonly IWeatherSensorFactory _sensorFactory;
    private readonly ILogger<AdapterWorker> _logger;
    private readonly IAdapterDevice _device;
    private readonly II2cWeatherSensor[] _sensors;
    private readonly long[] _sampleIndexes;
    private readonly int[] _consecutiveFailures;
    private readonly int[] _recoveryDelayPolls;
    private readonly bool[] _recoveredAfterFailure;
    private readonly uint _configuredI2cFrequencyKHz;
    private readonly int _warmupSamples;

    private const int MaximumRecoveryDelayPolls = 30;
    private static readonly TimeSpan I2cBusSettleDelay = TimeSpan.FromMilliseconds(20);
    private static readonly Lock RecoveryRateCacheLock = new();
    private static readonly Dictionary<uint, uint[]> RecoveryRateCache = new();
    private static ReadOnlySpan<uint> RecoveryI2cFrequencyKHz => I2cBusModes.RecoveryFrequenciesKHz;

    public uint ActiveI2cFrequencyKHz => _device.I2cBusFrequencyKbps;

    public AdapterWorker(
        AdapterOptions options,
        AcquisitionOptions acquisition,
        IAdapterDevice device,
        ITelemetryPipeline pipeline,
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
        _configuredI2cFrequencyKHz = options.I2cFrequencyKHz ?? acquisition.DefaultI2cFrequencyKHz;
        _device.I2cBusFrequencyKbps = _configuredI2cFrequencyKHz;
        _sensors = CreateSensors(_device, options);
        _sampleIndexes = new long[_sensors.Length];
        _consecutiveFailures = new int[_sensors.Length];
        _recoveryDelayPolls = new int[_sensors.Length];
        _recoveredAfterFailure = new bool[_sensors.Length];
        int periodMs = options.PeriodMs ?? acquisition.DefaultPeriodMs;
        _warmupSamples = acquisition.WarmupSeconds <= 0 ? 0 : Math.Max(1, acquisition.WarmupSeconds * 1000 / periodMs);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await TryResetAdapterControllerBeforeScanAsync(cancellationToken);
        var scan = ScanKnownSensorAddresses();
        LogSensorScan(scan);
        WarnForUnconfiguredDetectedSensors(scan);
        await InitializeSensorsAsync(scan, cancellationToken);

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

    private KnownBme680SensorScan ScanKnownSensorAddresses() =>
        new(
            _sensorFactory.TryDetect(_device, Bme680Hardware.PrimaryI2cAddress),
            _sensorFactory.TryDetect(_device, Bme680Hardware.SecondaryI2cAddress)
        );

    private async ValueTask TryResetAdapterControllerBeforeScanAsync(CancellationToken cancellationToken)
    {
        try
        {
            _logger.ZLogInformation($"Resetting adapter controller {_options.Serial} before I2C scan.");
            await _device.ResetControllerAsync(cancellationToken);
            _device.I2cBusFrequencyKbps = _configuredI2cFrequencyKHz;
            await WaitForI2cBusSettleAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(
                $"Adapter controller reset before scan failed for {_options.Serial}; continuing with scan: {ex.Message}"
            );
        }
    }

    private void LogSensorScan(KnownBme680SensorScan scan)
    {
        int detectedCount = (scan.DetectedPrimary ? 1 : 0) + (scan.DetectedSecondary ? 1 : 0);
        if (detectedCount == 0)
        {
            _logger.ZLogWarning($"Scan found 0 sensors on adapter {_options.Serial}");
            return;
        }

        if (detectedCount == 1)
        {
            byte address = scan.DetectedPrimary ? Bme680Hardware.PrimaryI2cAddress : Bme680Hardware.SecondaryI2cAddress;
            _logger.ZLogInformation(
                $"Scan found 1 sensor on adapter {_options.Serial} at address {Bme680Hardware.FormatHexAddress(address)}"
            );
            return;
        }

        _logger.ZLogInformation(
            $"Scan found 2 sensors on adapter {_options.Serial} at addresses {Bme680Hardware.SupportedAddressListLabel}"
        );
    }

    private void WarnForUnconfiguredDetectedSensors(KnownBme680SensorScan scan)
    {
        foreach (byte address in Bme680Hardware.KnownI2cAddresses)
        {
            if (IsKnownAddressDetected(address, scan) && !IsSensorAddressConfigured(address))
            {
                _logger.ZLogWarning(
                    $"BME680 sensor detected at address {Bme680Hardware.FormatHexAddress(address)} on adapter {_options.Serial} but it is not configured in appsettings.json"
                );
            }
        }
    }

    private bool IsSensorAddressConfigured(byte address)
    {
        for (int i = 0; i < _sensors.Length; i++)
        {
            if (_sensors[i].Endpoint.I2cAddress == address)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsKnownAddressDetected(byte address, KnownBme680SensorScan scan) =>
        address == Bme680Hardware.PrimaryI2cAddress ? scan.DetectedPrimary
        : address == Bme680Hardware.SecondaryI2cAddress ? scan.DetectedSecondary
        : _sensorFactory.TryDetect(_device, address);

    private async ValueTask InitializeSensorsAsync(KnownBme680SensorScan scan, CancellationToken cancellationToken)
    {
        for (int i = 0; i < _sensors.Length; i++)
        {
            await InitializeSensorAsync(i, scan, cancellationToken);
        }
    }

    private async ValueTask InitializeSensorAsync(
        int index,
        KnownBme680SensorScan scan,
        CancellationToken cancellationToken
    )
    {
        var sensor = _sensors[index];
        if (!IsKnownAddressDetected(sensor.Endpoint.I2cAddress, scan))
        {
            _logger.ZLogWarning(
                $"Sensor {sensor.Endpoint.StationId} on adapter {sensor.Endpoint.AdapterSerial} address 0x{sensor.Endpoint.I2cAddress:X2} was not detected during scan. Attempting BME680 reset and initialization anyway."
            );
        }

        var initialization = await TryOpenSensorWithBusFallbackAsync(
            sensor,
            reinitialize: false,
            resetControllerOnFailure: true,
            cancellationToken
        );
        if (initialization.Success)
        {
            _logger.ZLogInformation(
                $"Sensor {sensor.Endpoint.StationId} initialized on adapter {sensor.Endpoint.AdapterSerial} address 0x{sensor.Endpoint.I2cAddress:X2}"
            );

            ClearRecoveryState(index);
            await UpsertHealthyStatusAsync(sensor, cancellationToken);
            return;
        }

        var error = initialization.Error;
        if (error is System.IO.IOException ioEx)
        {
            _logger.ZLogWarning(
                $"Sensor {sensor.Endpoint.StationId} is not connected on adapter {sensor.Endpoint.AdapterSerial} address 0x{sensor.Endpoint.I2cAddress:X2}: {ioEx.Message}"
            );

            _consecutiveFailures[index]++;
            await UpsertOfflineStatusAsync(sensor, _consecutiveFailures[index], ioEx.Message, cancellationToken);
            return;
        }

        string message = error?.Message ?? "Unknown initialization failure.";
        _logger.ZLogError(
            error,
            $"Unexpected error initializing sensor {sensor.Endpoint.StationId} on adapter {sensor.Endpoint.AdapterSerial} address 0x{sensor.Endpoint.I2cAddress:X2}"
        );

        _consecutiveFailures[index]++;
        await UpsertOfflineStatusAsync(sensor, _consecutiveFailures[index], message, cancellationToken);
    }

    private async ValueTask<(bool Success, Exception? Error)> TryOpenSensorWithBusFallbackAsync(
        II2cWeatherSensor sensor,
        bool reinitialize,
        bool resetControllerOnFailure,
        CancellationToken cancellationToken
    )
    {
        uint startingFrequencyKHz = _device.I2cBusFrequencyKbps;
        var rates = GetI2cRecoveryRates(startingFrequencyKHz);
        var result = await TryOpenSensorAtRatesAsync(sensor, reinitialize, rates, cancellationToken);
        if (result.Success)
        {
            return result;
        }

        if (!resetControllerOnFailure)
        {
            return (false, CreateI2cRecoveryException(rates, result.Error, controllerResetAttempted: false));
        }

        var reset = await TryResetAdapterControllerAsync(sensor, cancellationToken);
        if (!reset.Success)
        {
            return (
                false,
                new System.IO.IOException(
                    $"I2C recovery failed after trying {FormatI2cRates(rates)} kHz; adapter controller reset failed: {reset.Error?.Message}",
                    reset.Error
                )
            );
        }

        _device.I2cBusFrequencyKbps = startingFrequencyKHz;
        await WaitForI2cBusSettleAsync(cancellationToken);
        result = await TryOpenSensorAtRatesAsync(sensor, reinitialize, rates, cancellationToken);
        if (result.Success)
        {
            return result;
        }

        return (false, CreateI2cRecoveryException(rates, result.Error, controllerResetAttempted: true));
    }

    private async ValueTask<(bool Success, Exception? Error)> TryOpenSensorAtRatesAsync(
        II2cWeatherSensor sensor,
        bool reinitialize,
        uint[] rates,
        CancellationToken cancellationToken
    )
    {
        Exception? lastError = null;
        for (int i = 0; i < rates.Length; i++)
        {
            uint rate = rates[i];
            var result = await TryOpenSensorAtRateAsync(
                sensor,
                reinitialize,
                rate,
                attempt: i + 1,
                attempts: rates.Length,
                firstRate: rates[0],
                cancellationToken
            );
            if (result.Success)
            {
                return result;
            }

            lastError = result.Error;
            if (i + 1 < rates.Length && result.Error is not null)
            {
                LogI2cOpenFailure(sensor, rate, result.Error);
            }
        }
        return (false, lastError);
    }

    private async ValueTask<(bool Success, Exception? Error)> TryOpenSensorAtRateAsync(
        II2cWeatherSensor sensor,
        bool reinitialize,
        uint rate,
        int attempt,
        int attempts,
        uint firstRate,
        CancellationToken cancellationToken
    )
    {
        _logger.ZLogInformation(
            $"Trying {GetI2cSpeedKind(rate, attempt)} I2C speed {rate} kHz for sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial} ({attempt}/{attempts})."
        );

        if (_device.I2cBusFrequencyKbps != rate)
        {
            _device.I2cBusFrequencyKbps = rate;
            await WaitForI2cBusSettleAsync(cancellationToken);
        }

        try
        {
            await OpenSensorAsync(sensor, reinitialize, cancellationToken);
            LogSuccessfulI2cOpen(sensor, rate, firstRate);
            return (true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, ex);
        }
    }

    private async ValueTask OpenSensorAsync(
        II2cWeatherSensor sensor,
        bool reinitialize,
        CancellationToken cancellationToken
    )
    {
        if (reinitialize)
        {
            await sensor.ReinitializeAsync(cancellationToken);
            return;
        }

        await sensor.InitializeAsync(cancellationToken);
    }

    private string GetI2cSpeedKind(uint rate, int attempt) =>
        rate == _configuredI2cFrequencyKHz ? "configured"
        : attempt == 1 ? "current"
        : "fallback";

    private void LogSuccessfulI2cOpen(II2cWeatherSensor sensor, uint rate, uint firstRate)
    {
        if (rate != firstRate || rate != _configuredI2cFrequencyKHz)
        {
            _logger.ZLogInformation(
                $"Sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial} responded at {rate} kHz I2C bus speed."
            );
        }

        if (rate != _configuredI2cFrequencyKHz)
        {
            _logger.ZLogWarning(
                $"Sensor {sensor.Endpoint.StationId} recovered at fallback I2C speed {rate} kHz; adapter {sensor.Endpoint.AdapterSerial} will keep {rate} kHz active until restart or reconfiguration."
            );
        }
    }

    private void LogI2cOpenFailure(II2cWeatherSensor sensor, uint rate, Exception error) =>
        _logger.ZLogDebug(
            $"Sensor {sensor.Endpoint.StationId} did not respond at {rate} kHz I2C bus speed: {error.Message}"
        );

    private async ValueTask<(bool Success, Exception? Error)> TryResetAdapterControllerAsync(
        II2cWeatherSensor sensor,
        CancellationToken cancellationToken
    )
    {
        try
        {
            _logger.ZLogWarning(
                $"Resetting adapter controller {sensor.Endpoint.AdapterSerial} after I2C recovery attempts failed for {sensor.Endpoint.StationId}."
            );
            await _device.ResetControllerAsync(cancellationToken);
            return (true, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning($"Adapter controller reset failed for {sensor.Endpoint.AdapterSerial}: {ex.Message}");
            return (false, ex);
        }
    }

    private static System.IO.IOException CreateI2cRecoveryException(
        uint[] rates,
        Exception? error,
        bool controllerResetAttempted
    ) =>
        new(
            controllerResetAttempted
                ? $"I2C recovery failed after trying {FormatI2cRates(rates)} kHz, resetting adapter controller, and retrying: {error?.Message ?? "unknown failure"}"
                : $"I2C recovery failed after trying {FormatI2cRates(rates)} kHz: {error?.Message ?? "unknown failure"}",
            error
        );

    private static string FormatI2cRates(uint[] rates) => string.Join(", ", rates);

    private static async ValueTask WaitForI2cBusSettleAsync(CancellationToken cancellationToken) =>
        await Task.Delay(I2cBusSettleDelay, cancellationToken);

    private static uint[] GetI2cRecoveryRates(uint startingFrequencyKHz)
    {
        lock (RecoveryRateCacheLock)
        {
            if (RecoveryRateCache.TryGetValue(startingFrequencyKHz, out var cachedRates))
            {
                return cachedRates;
            }

            var rates = CreateI2cRecoveryRates(startingFrequencyKHz);
            RecoveryRateCache[startingFrequencyKHz] = rates;
            return rates;
        }
    }

    private static uint[] CreateI2cRecoveryRates(uint startingFrequencyKHz)
    {
        Span<uint> rates = stackalloc uint[RecoveryI2cFrequencyKHz.Length + 1];
        int count = 0;

        count = AddUniqueI2cRate(rates, count, startingFrequencyKHz);
        for (int i = 0; i < RecoveryI2cFrequencyKHz.Length; i++)
        {
            uint recoveryRate = RecoveryI2cFrequencyKHz[i];
            if (recoveryRate < startingFrequencyKHz)
            {
                count = AddUniqueI2cRate(rates, count, recoveryRate);
            }
        }

        return rates[..count].ToArray();
    }

    private static int AddUniqueI2cRate(Span<uint> rates, int count, uint rate)
    {
        for (int i = 0; i < count; i++)
        {
            if (rates[i] == rate)
            {
                return count;
            }
        }

        rates[count++] = rate;
        return count;
    }

    private async ValueTask PollSensorAsync(int index, CancellationToken cancellationToken)
    {
        var sensor = _sensors[index];

        if (_consecutiveFailures[index] > 0)
        {
            if (_recoveredAfterFailure[index])
            {
                _recoveredAfterFailure[index] = false;
            }
            else if (_recoveryDelayPolls[index] > 0)
            {
                _recoveryDelayPolls[index]--;
                return;
            }
            else if (!await TryRecoverSensorAsync(index, sensor, cancellationToken))
            {
                return;
            }
        }

        var result = await sensor.ReadAsync(cancellationToken);

        if (result.IsOk)
        {
            await RecordSuccessfulReadAsync(index, sensor, result.GetValue(), cancellationToken);
        }
        else
        {
            await RecordFailedReadAsync(index, sensor, result.GetError(), cancellationToken);
        }
    }

    private async ValueTask<bool> TryRecoverSensorAsync(
        int index,
        II2cWeatherSensor sensor,
        CancellationToken cancellationToken
    )
    {
        bool isPresent = _sensorFactory.TryDetect(_device, sensor.Endpoint.I2cAddress);
        bool shouldLogWarning = ShouldLogRecoveryWarning(_consecutiveFailures[index] + 1);
        if (!isPresent && shouldLogWarning)
        {
            _logger.ZLogWarning(
                $"Sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial} is still not detected on I2C scan. Attempting BME680 reset and reinitialization anyway."
            );
        }
        else if (!isPresent)
        {
            _logger.ZLogDebug(
                $"Sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial} is still not detected on I2C scan."
            );
        }

        var recovery = await TryOpenSensorWithBusFallbackAsync(
            sensor,
            reinitialize: true,
            resetControllerOnFailure: shouldLogWarning,
            cancellationToken
        );
        if (recovery.Success)
        {
            _recoveryDelayPolls[index] = 0;
            _recoveredAfterFailure[index] = false;
            return true;
        }

        string errorMessage = recovery.Error?.Message ?? "Unknown reinitialization failure.";
        if (shouldLogWarning)
        {
            _logger.ZLogWarning(
                $"Reinitialization failed for {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial}: {errorMessage}"
            );
        }
        else
        {
            _logger.ZLogDebug(
                $"Reinitialization failed for {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial}: {errorMessage}"
            );
        }

        _consecutiveFailures[index]++;
        ScheduleRecoveryRetry(index);
        await UpsertOfflineStatusAsync(
            sensor,
            _consecutiveFailures[index],
            isPresent
                ? $"Reinitialization failed: {errorMessage}"
                : $"Sensor not detected on I2C bus; reinitialization failed: {errorMessage}",
            cancellationToken
        );
        return false;
    }

    private static bool ShouldLogRecoveryWarning(int consecutiveFailureAttempt) =>
        consecutiveFailureAttempt <= 3 || consecutiveFailureAttempt % 10 == 0;

    private static int CalculateRecoveryDelayPolls(int consecutiveFailures)
    {
        int exponent = Math.Clamp(consecutiveFailures - 1, 0, 5);
        return Math.Min(1 << exponent, MaximumRecoveryDelayPolls);
    }

    private void ScheduleRecoveryRetry(int index)
    {
        _recoveredAfterFailure[index] = false;
        _recoveryDelayPolls[index] = CalculateRecoveryDelayPolls(_consecutiveFailures[index]);
    }

    private void ClearRecoveryState(int index)
    {
        _consecutiveFailures[index] = 0;
        _recoveryDelayPolls[index] = 0;
        _recoveredAfterFailure[index] = false;
    }

    private async ValueTask RecordSuccessfulReadAsync(
        int index,
        II2cWeatherSensor sensor,
        RawBme680Reading raw,
        CancellationToken cancellationToken
    )
    {
        long sampleIndex = ++_sampleIndexes[index];
        bool isWarmup = _warmupSamples > 0 && sampleIndex <= _warmupSamples;
        await _pipeline.ProcessAsync(sensor.Endpoint, raw, sampleIndex, isWarmup, cancellationToken);
        TagList tags = default;
        tags.Add("station_id", sensor.Endpoint.StationId);
        MeteoMeters.Readings.Add(1, in tags);

        ClearRecoveryState(index);
        await UpsertHealthyStatusAsync(sensor, cancellationToken);
    }

    private async ValueTask RecordFailedReadAsync(
        int index,
        II2cWeatherSensor sensor,
        SensorReadError error,
        CancellationToken cancellationToken
    )
    {
        if (error.IsTransient)
        {
            _logger.ZLogWarning(
                $"Sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial} is not connected or failed to read: {error.Message}"
            );
        }
        else
        {
            _logger.ZLogError(
                $"Unexpected error reading sensor {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial}: {error.Message}"
            );
        }

        TagList tags = default;
        tags.Add("station_id", sensor.Endpoint.StationId);
        tags.Add("error", error.Message);
        MeteoMeters.ReadFailures.Add(1, in tags);

        _consecutiveFailures[index]++;
        _recoveredAfterFailure[index] = false;
        await UpsertOfflineStatusAsync(sensor, _consecutiveFailures[index], error.Message, cancellationToken);

        bool shouldLogWarning = ShouldLogRecoveryWarning(_consecutiveFailures[index]);
        var recovery = await TryOpenSensorWithBusFallbackAsync(
            sensor,
            reinitialize: true,
            resetControllerOnFailure: shouldLogWarning,
            cancellationToken
        );
        if (recovery.Success)
        {
            _recoveryDelayPolls[index] = 0;
            _recoveredAfterFailure[index] = true;
            return;
        }

        ScheduleRecoveryRetry(index);
        string errorMessage = recovery.Error?.Message ?? "Unknown reinitialization failure.";
        if (shouldLogWarning)
        {
            _logger.ZLogWarning(
                $"Reinitialization failed for {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial}: {errorMessage}"
            );
        }
        else
        {
            _logger.ZLogDebug(
                $"Reinitialization failed for {sensor.Endpoint.StationId} on {sensor.Endpoint.AdapterSerial}: {errorMessage}"
            );
        }
    }

    private ValueTask UpsertHealthyStatusAsync(II2cWeatherSensor sensor, CancellationToken cancellationToken)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return _statusStore.UpsertAsync(
            new SensorStatus(
                sensor.Endpoint.StationId,
                sensor.Endpoint.AdapterSerial,
                sensor.Endpoint.I2cAddress,
                LastSeenUtc: now,
                LastSuccessUtc: now,
                LastErrorUtc: null,
                LastError: null,
                ConsecutiveFailures: 0,
                State: SensorState.Healthy
            ),
            cancellationToken
        );
    }

    private ValueTask UpsertOfflineStatusAsync(
        II2cWeatherSensor sensor,
        int consecutiveFailures,
        string lastError,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return _statusStore.UpsertAsync(
            new SensorStatus(
                sensor.Endpoint.StationId,
                sensor.Endpoint.AdapterSerial,
                sensor.Endpoint.I2cAddress,
                LastSeenUtc: now,
                LastSuccessUtc: null,
                LastErrorUtc: now,
                LastError: lastError,
                ConsecutiveFailures: consecutiveFailures,
                State: SensorState.Offline
            ),
            cancellationToken
        );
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
                config.ElevationM,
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
        List<Exception>? exceptions = null;
        for (int i = 0; i < _sensors.Length; i++)
        {
            try
            {
                await _sensors[i].DisposeAsync();
            }
            catch (Exception ex)
            {
                exceptions ??= [];
                exceptions.Add(ex);
            }
        }

        try
        {
            _device.Dispose();
        }
        catch (Exception ex)
        {
            exceptions ??= [];
            exceptions.Add(ex);
        }

        if (exceptions is not null)
        {
            throw new AggregateException("One or more adapter worker resources failed to dispose.", exceptions);
        }
    }

    private readonly record struct KnownBme680SensorScan(bool DetectedPrimary, bool DetectedSecondary);
}
