using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Acquisition;

public static class AcquisitionServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationAcquisition(this IServiceCollection services)
    {
        services.AddSingleton<AdapterConcurrencyLimiter>();
        services.AddSingleton<AdapterAutoDiscovery>();
        services.AddSingleton<IAdapterWorkerFactory, AdapterWorkerFactory>();
        services.AddSingleton<AdapterFleetService>();
        services.AddSingleton<IAdapterFleetCoordinator>(sp => sp.GetRequiredService<AdapterFleetService>());
        services.AddHostedService(sp => sp.GetRequiredService<AdapterFleetService>());
        services.AddHealthChecks().AddCheck<AdapterHealthCheck>("adapters", tags: ["ready"]);
        return services;
    }
}
