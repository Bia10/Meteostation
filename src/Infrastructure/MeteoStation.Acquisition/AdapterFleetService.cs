using System.Buffers;
using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZLogger;

namespace MeteoStation.Acquisition;

public sealed class AdapterFleetService : BackgroundService, IAdapterFleetCoordinator
{
    private static readonly TimeSpan WorkerShutdownTimeout = TimeSpan.FromSeconds(10);

    private readonly MeteoStationOptions _startupOptions;
    private readonly IMeteoStationSettings _settings;
    private readonly IReadingStore _readingStore;
    private readonly IAdapterHardwareProvider _hardwareProvider;
    private readonly AdapterAutoDiscovery _autoDiscovery;
    private readonly IAdapterWorkerFactory _workerFactory;
    private readonly ILogger<AdapterFleetService> _logger;

    private readonly Dictionary<
        string,
        (IAdapterWorker Worker, Task Task, CancellationTokenSource Cts)
    > _activeWorkers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AdapterReconnectStatus> _reconnectStatuses = new(
        StringComparer.OrdinalIgnoreCase
    );
    private readonly System.Threading.Lock _lock = new();
    private readonly SemaphoreSlim _reconnectSignal = new(0, 1);
    private CancellationToken _stopCancellationToken;

    public AdapterFleetService(
        IOptions<MeteoStationOptions> options,
        IMeteoStationSettings settings,
        IReadingStore readingStore,
        IAdapterHardwareProvider hardwareProvider,
        AdapterAutoDiscovery autoDiscovery,
        IAdapterWorkerFactory workerFactory,
        ILogger<AdapterFleetService> logger
    )
    {
        _startupOptions = options.Value;
        _settings = settings;
        _readingStore = readingStore;
        _hardwareProvider = hardwareProvider;
        _autoDiscovery = autoDiscovery;
        _workerFactory = workerFactory;
        _logger = logger;
    }

    public override void Dispose()
    {
        base.Dispose();
        if (ExecuteTask is not { IsCompleted: false })
        {
            DisposeReconnectSignal();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _stopCancellationToken = cancellationToken;
        await base.StopAsync(cancellationToken);
        DisposeReconnectSignal();
    }

    public IReadOnlyCollection<string> GetActiveAdapterSerials()
    {
        lock (_lock)
        {
            return _activeWorkers.Keys.ToArray();
        }
    }

    public bool IsAdapterActive(string serial)
    {
        lock (_lock)
        {
            return _activeWorkers.ContainsKey(serial);
        }
    }

    public AdapterReconnectStatus GetAdapterReconnectStatus(string serial)
    {
        lock (_lock)
        {
            return _reconnectStatuses.TryGetValue(serial, out var status) ? status : AdapterReconnectStatus.Idle;
        }
    }

    public AdapterRuntimeStatus GetAdapterRuntimeStatus(string serial)
    {
        lock (_lock)
        {
            return _activeWorkers.TryGetValue(serial, out var worker) && !worker.Task.IsCompleted
                ? new AdapterRuntimeStatus(worker.Worker.ActiveI2cFrequencyKHz)
                : default;
        }
    }

    public AdapterHardwareStatus GetAdapterHardwareStatus(string serial)
    {
        var status = _autoDiscovery.GetCachedHardwareStatus(serial);
        if (status.IsPresent)
        {
            return status;
        }

        lock (_lock)
        {
            return _activeWorkers.TryGetValue(serial, out var worker) && !worker.Task.IsCompleted
                ? new AdapterHardwareStatus(true, 0, "available", null)
                : status;
        }
    }

    public MeteoStationOptions GetEffectiveOptions(MeteoStationOptions options) => _autoDiscovery.ApplyCached(options);

    public long EffectiveOptionsRevision => _autoDiscovery.Revision;

    public bool RequestAdapterReconnect(string serial)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return false;
        }

        serial = serial.Trim();

        (IAdapterWorker Worker, Task Task, CancellationTokenSource Cts) activeWorker;
        bool hasActiveWorker;
        lock (_lock)
        {
            hasActiveWorker = _activeWorkers.TryGetValue(serial, out activeWorker);
            _reconnectStatuses[serial] = new AdapterReconnectStatus(
                "pending",
                DateTimeOffset.UtcNow,
                null,
                hasActiveWorker ? "Stopping adapter worker before restart." : "Waiting for adapter worker start."
            );
        }

        _logger.ZLogInformation($"Manual reconnect requested for adapter {serial}");
        if (hasActiveWorker)
        {
            CancelWorker(activeWorker.Cts, "manual reconnect", serial);
            _ = WakeWhenWorkerStopsAsync(activeWorker.Task);
        }

        WakeReconciliationLoop();
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _readingStore.InitializeAsync(stoppingToken);
        await _settings.InitializeAsync(stoppingToken);

        var effectiveOptions = _settings.Current.ApplyTo(_startupOptions);
        if (!LogConfigurationErrors(effectiveOptions))
        {
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var devices = _hardwareProvider.GetConnectedAdapters();
                effectiveOptions = await _autoDiscovery.UpdateAndApplyAsync(
                    _settings.Current.ApplyTo(_startupOptions),
                    devices,
                    GetActiveAdapterSerials(),
                    stoppingToken
                );

                StopInactiveWorkers(devices);
                await StartConfiguredWorkersAsync(effectiveOptions, devices, stoppingToken);

                try
                {
                    await _reconnectSignal.WaitAsync(
                        TimeSpan.FromSeconds(effectiveOptions.Acquisition.AdapterRetrySeconds),
                        stoppingToken
                    );
                }
                catch (ObjectDisposedException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
        finally
        {
            await StopActiveWorkersAsync(_stopCancellationToken);
        }
    }

    private bool LogConfigurationErrors(MeteoStationOptions options)
    {
        string[] errors = OptionsValidation.Validate(options);
        if (errors.Length == 0)
        {
            return true;
        }

        foreach (string error in errors)
        {
            _logger.ZLogError($"Configuration error: {error}");
        }

        return false;
    }

    private void StopInactiveWorkers(IReadOnlyList<AdapterIdentity> devices)
    {
        string[] rentedSerials = RentActiveWorkerSerials(out int activeCount);
        try
        {
            for (int i = 0; i < activeCount; i++)
            {
                ReconcileActiveWorker(rentedSerials[i], devices);
            }
        }
        finally
        {
            ArrayPool<string>.Shared.Return(rentedSerials, clearArray: true);
        }
    }

    private string[] RentActiveWorkerSerials(out int activeCount)
    {
        int workerCount;
        lock (_lock)
        {
            workerCount = _activeWorkers.Count;
        }

        string[] rentedSerials = ArrayPool<string>.Shared.Rent(workerCount);
        activeCount = 0;
        lock (_lock)
        {
            foreach (string key in _activeWorkers.Keys)
            {
                rentedSerials[activeCount++] = key;
            }
        }

        return rentedSerials;
    }

    private void ReconcileActiveWorker(string serial, IReadOnlyList<AdapterIdentity> devices)
    {
        (IAdapterWorker Worker, Task Task, CancellationTokenSource Cts) activeWorker;
        lock (_lock)
        {
            if (!_activeWorkers.TryGetValue(serial, out activeWorker))
            {
                return;
            }
        }

        var (_, task, cts) = activeWorker;
        if (task.IsCompleted)
        {
            if (RemoveActiveWorker(serial))
            {
                cts.Dispose();
            }

            return;
        }

        if (!IsDeviceConnected(devices, serial))
        {
            _logger.ZLogWarning($"Adapter {serial} was unplugged. Stopping worker.");
            CancelWorker(cts, "adapter unplug", serial);
        }
    }

    private bool RemoveActiveWorker(string serial)
    {
        lock (_lock)
        {
            return _activeWorkers.Remove(serial);
        }
    }

    private async Task StartConfiguredWorkersAsync(
        MeteoStationOptions effectiveOptions,
        IReadOnlyList<AdapterIdentity> devices,
        CancellationToken stoppingToken
    )
    {
        foreach (var adapterOptions in effectiveOptions.Adapters)
        {
            if (IsAdapterActive(adapterOptions.Serial))
            {
                continue;
            }

            if (!IsDeviceConnected(devices, adapterOptions.Serial))
            {
                _logger.ZLogWarning($"Configured adapter {adapterOptions.Serial} was not found");
                MarkReconnectFailedIfPending(adapterOptions.Serial, "Adapter is not connected.");
                continue;
            }

            if (adapterOptions.Sensors.Length == 0)
            {
                MarkReconnectFailedIfPending(
                    adapterOptions.Serial,
                    GetAdapterHardwareStatus(adapterOptions.Serial).Message
                        ?? $"Adapter is connected, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}."
                );
                continue;
            }

            await TryStartWorkerAsync(adapterOptions, stoppingToken);
        }
    }

    private async Task TryStartWorkerAsync(AdapterOptions adapterOptions, CancellationToken stoppingToken)
    {
        IAdapterDevice? adapterDevice = null;
        IAdapterWorker? worker = null;
        CancellationTokenSource? workerCts = null;
        try
        {
            adapterDevice = _hardwareProvider.OpenAdapter(adapterOptions.Serial);
            worker = _workerFactory.Create(adapterOptions, adapterDevice);
            adapterDevice = null;

            workerCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            Task workerTask = RunWorkerAsync(worker, adapterOptions.Serial, workerCts.Token);
            AddActiveWorker(adapterOptions.Serial, worker, workerTask, workerCts);
            worker = null;
            MarkReconnectWorkerStartedIfPending(
                adapterOptions.Serial,
                "Adapter worker is running; waiting for configured sensor recovery."
            );
            workerCts = null;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            workerCts?.Dispose();
            await DisposeWorkerAfterStartupFailureAsync(worker, adapterOptions.Serial);
            DisposeAdapterDeviceAfterStartupFailure(adapterDevice, adapterOptions.Serial);
            throw;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to start adapter worker for serial {adapterOptions.Serial}");
            MarkReconnectFailedIfPending(adapterOptions.Serial, ex.Message);
            workerCts?.Dispose();
            await DisposeWorkerAfterStartupFailureAsync(worker, adapterOptions.Serial);
            DisposeAdapterDeviceAfterStartupFailure(adapterDevice, adapterOptions.Serial);
        }
    }

    private void AddActiveWorker(
        string serial,
        IAdapterWorker worker,
        Task workerTask,
        CancellationTokenSource workerCts
    )
    {
        lock (_lock)
        {
            _activeWorkers[serial] = (worker, workerTask, workerCts);
        }
    }

    private void MarkReconnectWorkerStartedIfPending(string serial, string message)
    {
        lock (_lock)
        {
            if (!_reconnectStatuses.TryGetValue(serial, out var current) || !current.IsPending)
            {
                return;
            }

            _reconnectStatuses[serial] = current with { Message = message };
        }
    }

    private void MarkReconnectFailedIfPending(string serial, string message)
    {
        lock (_lock)
        {
            if (!_reconnectStatuses.TryGetValue(serial, out var current) || !current.IsPending)
            {
                return;
            }

            _reconnectStatuses[serial] = current with
            {
                State = "failed",
                CompletedAtUtc = DateTimeOffset.UtcNow,
                Message = message,
            };
        }
    }

    private async ValueTask DisposeWorkerAfterStartupFailureAsync(IAdapterWorker? worker, string serial)
    {
        if (worker is null)
        {
            return;
        }

        try
        {
            await worker.DisposeAsync();
        }
        catch (Exception disposeEx)
        {
            _logger.ZLogError(disposeEx, $"Failed to dispose adapter worker for serial {serial} after startup failure");
        }
    }

    private void DisposeAdapterDeviceAfterStartupFailure(IAdapterDevice? adapterDevice, string serial)
    {
        try
        {
            adapterDevice?.Dispose();
        }
        catch (Exception disposeEx)
        {
            _logger.ZLogError(disposeEx, $"Failed to dispose adapter device for serial {serial} after startup failure");
        }
    }

    private async Task StopActiveWorkersAsync(CancellationToken cancellationToken)
    {
        List<(IAdapterWorker Worker, Task Task, CancellationTokenSource Cts)> remainingWorkers =
            SnapshotActiveWorkers();

        try
        {
            CancelWorkers(remainingWorkers);
            if (remainingWorkers.Count > 0)
            {
                await WaitForWorkersAsync(remainingWorkers, WorkerShutdownTimeout, _logger, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Error while waiting for remaining adapter workers during shutdown");
        }
        finally
        {
            DisposeAndClearActiveWorkers();
        }
    }

    private List<(IAdapterWorker Worker, Task Task, CancellationTokenSource Cts)> SnapshotActiveWorkers()
    {
        lock (_lock)
        {
            return [.. _activeWorkers.Values];
        }
    }

    private void CancelWorkers(List<(IAdapterWorker Worker, Task Task, CancellationTokenSource Cts)> workers)
    {
        foreach (var (_, _, cts) in workers)
        {
            CancelWorker(cts, "shutdown");
        }
    }

    private static async Task WaitForWorkersAsync(
        List<(IAdapterWorker Worker, Task Task, CancellationTokenSource Cts)> workers,
        TimeSpan timeout,
        ILogger<AdapterFleetService> logger,
        CancellationToken cancellationToken
    )
    {
        var workerTasks = new Task[workers.Count];
        for (int i = 0; i < workers.Count; i++)
        {
            workerTasks[i] = workers[i].Task;
        }

        Task allWorkers = Task.WhenAll(workerTasks);
        Task completed = await Task.WhenAny(allWorkers, Task.Delay(timeout, cancellationToken));
        if (completed == allWorkers)
        {
            await allWorkers;
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        logger.ZLogWarning($"Timed out while waiting {timeout.TotalSeconds:0.#} seconds for adapter workers to stop.");
    }

    private void DisposeAndClearActiveWorkers()
    {
        lock (_lock)
        {
            foreach (var (_, _, cts) in _activeWorkers.Values)
            {
                cts.Dispose();
            }
            _activeWorkers.Clear();
        }
    }

    private async Task RunWorkerAsync(IAdapterWorker worker, string serial, CancellationToken cancellationToken)
    {
        try
        {
            await using (worker)
            {
                await worker.RunAsync(cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.ZLogError(ex, $"Adapter worker for serial {serial} failed");
        }
    }

    private async Task WakeWhenWorkerStopsAsync(Task workerTask)
    {
        try
        {
            await workerTask.ConfigureAwait(false);
        }
        catch { }

        WakeReconciliationLoop();
    }

    private void WakeReconciliationLoop()
    {
        try
        {
            _reconnectSignal.Release();
        }
        catch (ObjectDisposedException) { }
        catch (SemaphoreFullException) { }
    }

    private void CancelWorker(CancellationTokenSource cts, string reason, string? serial = null)
    {
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            if (serial is null)
            {
                _logger.ZLogDebug($"Adapter worker cancellation source was already disposed during {reason}.");
                return;
            }

            _logger.ZLogDebug($"Adapter worker cancellation source for {serial} was already disposed during {reason}.");
        }
        catch (Exception ex)
        {
            if (serial is null)
            {
                _logger.ZLogError(ex, $"Error while canceling adapter worker during {reason}");
                return;
            }

            _logger.ZLogError(ex, $"Error while canceling adapter worker for {serial} during {reason}");
        }
    }

    private void DisposeReconnectSignal()
    {
        try
        {
            _reconnectSignal.Dispose();
        }
        catch (ObjectDisposedException) { }
    }

    private static bool IsDeviceConnected(
        System.Collections.Generic.IReadOnlyList<AdapterIdentity> devices,
        string serial
    )
    {
        for (int i = 0; i < devices.Count; i++)
        {
            if (string.Equals(devices[i].Serial, serial, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
