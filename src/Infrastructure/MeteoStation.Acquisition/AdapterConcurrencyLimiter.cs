namespace MeteoStation.Acquisition;

using MeteoStation.Configuration;

public sealed class AdapterConcurrencyLimiter : IDisposable
{
    private readonly Func<int> _limitProvider;
    private readonly Lock _lock = new();
    private readonly Queue<TaskCompletionSource<Releaser>> _waiters = new();
    private int _activeLeases;
    private bool _disposed;

    public AdapterConcurrencyLimiter(int maxConcurrentAdapters)
        : this(() => maxConcurrentAdapters) { }

    public AdapterConcurrencyLimiter(IMeteoStationSettings settings)
        : this(() => settings.Current.Acquisition.MaxConcurrentAdapters) { }

    private AdapterConcurrencyLimiter(Func<int> limitProvider) => _limitProvider = limitProvider;

    public async ValueTask<Releaser> EnterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        TaskCompletionSource<Releaser> waiter;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            int limit = Math.Max(1, _limitProvider());
            if (_activeLeases < limit)
            {
                _activeLeases++;
                return new Releaser(this);
            }

            waiter = new TaskCompletionSource<Releaser>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Enqueue(waiter);
        }

        using var registration = cancellationToken.Register(
            static state => ((TaskCompletionSource<Releaser>)state!).TrySetCanceled(),
            waiter
        );

        return await waiter.Task.ConfigureAwait(false);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            while (_waiters.TryDequeue(out var waiter))
            {
                waiter.TrySetException(new ObjectDisposedException(nameof(AdapterConcurrencyLimiter)));
            }
        }
    }

    public struct Releaser : IDisposable
    {
        private AdapterConcurrencyLimiter? _limiter;

        public Releaser(AdapterConcurrencyLimiter limiter) => _limiter = limiter;

        public void Dispose()
        {
            var limiter = Interlocked.Exchange(ref _limiter, null);
            limiter?.Release();
        }
    }

    private void Release()
    {
        lock (_lock)
        {
            if (_activeLeases > 0)
            {
                _activeLeases--;
            }

            GrantAvailableWaiters();
        }
    }

    private void GrantAvailableWaiters()
    {
        int limit = Math.Max(1, _limitProvider());
        while (_activeLeases < limit && _waiters.TryDequeue(out var waiter))
        {
            _activeLeases++;
            if (waiter.TrySetResult(new Releaser(this)))
            {
                continue;
            }

            _activeLeases--;
        }
    }
}
