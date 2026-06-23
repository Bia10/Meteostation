using System;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MeteoStation.Observability;

public sealed class SensorHealthCheck : IHealthCheck
{
    private readonly IStatusStore _statusStore;

    public SensorHealthCheck(IStatusStore statusStore)
    {
        _statusStore = statusStore;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var status = await _statusStore.GetAllAsync(cancellationToken);
            if (status.Length == 0)
            {
                return HealthCheckResult.Healthy("No sensor status records exist yet.");
            }

            int unhealthyCount = 0;
            ReadOnlySpan<SensorStatus> statusSpan = status;
            foreach (ref readonly var s in statusSpan)
            {
                if (s.State is SensorState.Degraded or SensorState.Offline or SensorState.Missing)
                {
                    unhealthyCount++;
                }
            }

            if (unhealthyCount > 0)
            {
                return HealthCheckResult.Degraded($"{unhealthyCount} sensors need attention.");
            }

            return HealthCheckResult.Healthy("All active sensors are healthy.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Failed to retrieve sensor statuses.", ex);
        }
    }
}
