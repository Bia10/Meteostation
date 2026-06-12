using System.Buffers;
using System.Collections.Frozen;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition;

public sealed class AdapterFleetService : BackgroundService
{
    private readonly MeteoStationOptions _options;
    private readonly IReadingStore _readingStore;
    private readonly IAdapterHardwareProvider _hardwareProvider;
    private readonly IAdapterWorkerFactory _workerFactory;
    private readonly ILogger<AdapterFleetService> _logger;

    private readonly Dictionary<string, (Task Task, CancellationTokenSource Cts)> _activeWorkers = new(
        StringComparer.OrdinalIgnoreCase
    );
    private readonly System.Threading.Lock _lock = new();

    public AdapterFleetService(
        IOptions<MeteoStationOptions> options,
        IReadingStore readingStore,
        IAdapterHardwareProvider hardwareProvider,
        IAdapterWorkerFactory workerFactory,
        ILogger<AdapterFleetService> logger
    )
    {
        _options = options.Value;
        _readingStore = readingStore;
        _hardwareProvider = hardwareProvider;
        _workerFactory = workerFactory;
        _logger = logger;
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _readingStore.InitializeAsync(stoppingToken);

        string[] errors = OptionsValidation.Validate(_options);
        if (errors.Length != 0)
        {
            foreach (string error in errors)
            {
                _logger.LogError("Configuration error: {Error}", error);
            }
            return;
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var devices = _hardwareProvider.GetConnectedAdapters();

                // Rent a key array from ArrayPool to avoid List<string> heap allocations
                int workerCount;
                lock (_lock)
                {
                    workerCount = _activeWorkers.Count;
                }

                string[] rentedSerials = ArrayPool<string>.Shared.Rent(workerCount);
                int activeCount = 0;
                lock (_lock)
                {
                    foreach (var key in _activeWorkers.Keys)
                    {
                        rentedSerials[activeCount++] = key;
                    }
                }

                try
                {
                    for (int i = 0; i < activeCount; i++)
                    {
                        string serial = rentedSerials[i];
                        (Task Task, CancellationTokenSource Cts) activeWorker;
                        lock (_lock)
                        {
                            if (!_activeWorkers.TryGetValue(serial, out var entry))
                            {
                                continue;
                            }
                            activeWorker = entry;
                        }

                        var (task, cts) = activeWorker;
                        if (task.IsCompleted)
                        {
                            cts.Dispose();
                            lock (_lock)
                            {
                                _activeWorkers.Remove(serial);
                            }
                            continue;
                        }

                        bool isStillConnected = IsDeviceConnected(devices, serial);
                        if (!isStillConnected)
                        {
                            _logger.LogWarning("Adapter {Serial} was unplugged. Stopping worker.", serial);
                            cts.Cancel();
                        }
                    }
                }
                finally
                {
                    ArrayPool<string>.Shared.Return(rentedSerials, clearArray: true);
                }

                foreach (var adapterOptions in _options.Adapters)
                {
                    bool containsKey;
                    lock (_lock)
                    {
                        containsKey = _activeWorkers.ContainsKey(adapterOptions.Serial);
                    }

                    if (containsKey)
                    {
                        continue;
                    }

                    if (!IsDeviceConnected(devices, adapterOptions.Serial))
                    {
                        _logger.LogWarning("Configured adapter {Serial} was not found", adapterOptions.Serial);
                        continue;
                    }

                    IAdapterDevice adapterDevice;
                    try
                    {
                        adapterDevice = _hardwareProvider.OpenAdapter(adapterOptions.Serial);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to open adapter {Serial}", adapterOptions.Serial);
                        continue;
                    }

                    var worker = _workerFactory.Create(adapterOptions, adapterDevice);

                    var workerCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    lock (_lock)
                    {
                        _activeWorkers[adapterOptions.Serial] = (
                            RunWorkerAsync(worker, adapterOptions.Serial, workerCts.Token),
                            workerCts
                        );
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(_options.Acquisition.AdapterRetrySeconds), stoppingToken);
            }
        }
        finally
        {
            List<Task> remainingTasks;
            lock (_lock)
            {
                remainingTasks = _activeWorkers.Values.Select(v => v.Task).ToList();
            }

            if (remainingTasks.Count > 0)
            {
                try
                {
                    await Task.WhenAll(remainingTasks);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Error while waiting for remaining adapter workers during shutdown");
                }
            }

            lock (_lock)
            {
                foreach (var (_, cts) in _activeWorkers.Values)
                {
                    cts.Dispose();
                }
                _activeWorkers.Clear();
            }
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
            _logger.LogError(ex, "Adapter worker for serial {Serial} failed", serial);
        }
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
