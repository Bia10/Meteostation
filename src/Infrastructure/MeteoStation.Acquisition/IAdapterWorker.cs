using System;
using System.Threading;
using System.Threading.Tasks;

namespace MeteoStation.Acquisition;

public interface IAdapterWorker : IAsyncDisposable
{
    Task RunAsync(CancellationToken cancellationToken);
}
