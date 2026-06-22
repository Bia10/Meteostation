using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition;

public sealed class AdapterHealthCheck(AdapterFleetService fleet, IOptions<MeteoStationOptions> options) : IHealthCheck
{
    private readonly AdapterFleetService _fleet = fleet;
    private readonly MeteoStationOptions _options = options.Value;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var configuredAdapters = _options.Adapters;

            List<string>? missingAdapters = null;
            foreach (var adapter in configuredAdapters)
            {
                if (!_fleet.IsAdapterActive(adapter.Serial))
                {
                    missingAdapters ??= [];
                    missingAdapters.Add(adapter.Name);
                }
            }

            if (missingAdapters is { Count: > 0 })
            {
                return Task.FromResult(
                    HealthCheckResult.Degraded($"Configured adapters are missing: {string.Join(", ", missingAdapters)}")
                );
            }

            return Task.FromResult(HealthCheckResult.Healthy("All configured adapters are active."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Failed to retrieve adapter health.", ex));
        }
    }
}
