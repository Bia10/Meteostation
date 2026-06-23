using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition;

public sealed class AdapterHealthCheck(
    AdapterFleetService fleet,
    IOptions<MeteoStationOptions> options,
    IMeteoStationSettings settings
) : IHealthCheck
{
    private readonly AdapterFleetService _fleet = fleet;
    private readonly MeteoStationOptions _startupOptions = options.Value;
    private readonly IMeteoStationSettings _settings = settings;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await _settings.InitializeAsync(cancellationToken);
            var configuredAdapters = _fleet.GetEffectiveOptions(_settings.Current.ApplyTo(_startupOptions)).Adapters;
            if (configuredAdapters.Length == 0)
            {
                return HealthCheckResult.Degraded("No adapters are configured or detected.");
            }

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
                return HealthCheckResult.Degraded(
                    $"Configured adapters are missing: {string.Join(", ", missingAdapters)}"
                );
            }

            return HealthCheckResult.Healthy("All configured adapters are active.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Failed to retrieve adapter health.", ex);
        }
    }
}
