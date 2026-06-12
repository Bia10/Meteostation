using MeteoStation.Abstractions.Status;

namespace MeteoStation.Abstractions.Storage;

public interface IStatusStore
{
    ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken);

    ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken);
}
