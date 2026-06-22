using MeteoStation.Abstractions.Hardware;
using MeteoStation.Configuration;

namespace MeteoStation.Acquisition;

public interface IAdapterWorkerFactory
{
    IAdapterWorker Create(AdapterOptions options, IAdapterDevice device);
}
