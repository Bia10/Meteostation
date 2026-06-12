using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition;

public sealed class AdapterHealthCheck : IHealthCheck
{
    private readonly AdapterFleetService _fleet;
    private readonly MeteoStationOptions _options;

    public AdapterHealthCheck(AdapterFleetService fleet, IOptions<MeteoStationOptions> options)
    {
        _fleet = fleet;
        _options = options.Value;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            var activeSerials = _fleet.GetActiveAdapterSerials();
            var configuredAdapters = _options.Adapters;

            var missingAdapters = new List<string>();
            foreach (var adapter in configuredAdapters)
            {
                if (!activeSerials.Contains(adapter.Serial, StringComparer.OrdinalIgnoreCase))
                {
                    missingAdapters.Add(adapter.Name);
                }
            }

            if (missingAdapters.Count > 0)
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
