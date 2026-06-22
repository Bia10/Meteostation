using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Observability;

public static class ObservabilityServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationObservability(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<SensorHealthCheck>("sensors", tags: ["ready"]);
        return services;
    }
}
