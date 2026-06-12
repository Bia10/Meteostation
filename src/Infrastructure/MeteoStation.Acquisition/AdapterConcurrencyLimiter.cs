namespace MeteoStation.Acquisition;

public sealed class AdapterConcurrencyLimiter : IDisposable
{
    private readonly SemaphoreSlim _semaphore;

    public AdapterConcurrencyLimiter(int maxConcurrentAdapters) =>
        _semaphore = new SemaphoreSlim(Math.Max(1, maxConcurrentAdapters));

    public async ValueTask<Releaser> EnterAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Releaser(_semaphore);
    }

    public void Dispose()
    {
        _semaphore.Dispose();
    }

    public struct Releaser : IDisposable
    {
        private SemaphoreSlim? _semaphore;

        public Releaser(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose()
        {
            var sem = Interlocked.Exchange(ref _semaphore, null);
            sem?.Release();
        }
    }
}
