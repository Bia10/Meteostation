using System;
using System.Threading;
using System.Threading.Tasks;

namespace MeteoStation.Acquisition;

public interface IAdapterWorker : IAsyncDisposable
{
    uint ActiveI2cFrequencyKHz { get; }
    Task RunAsync(CancellationToken cancellationToken);
}
