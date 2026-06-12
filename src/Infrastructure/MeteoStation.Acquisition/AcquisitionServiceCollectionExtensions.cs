using MeteoStation.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Acquisition;

public static class AcquisitionServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationAcquisition(this IServiceCollection services)
    {
        services.AddSingleton(sp => new AdapterConcurrencyLimiter(
            sp.GetRequiredService<MeteoStationOptions>().Acquisition.MaxConcurrentAdapters
        ));
        services.AddSingleton<IAdapterWorkerFactory, AdapterWorkerFactory>();
        services.AddSingleton<AdapterFleetService>();
        services.AddHostedService(sp => sp.GetRequiredService<AdapterFleetService>());
        services.AddHealthChecks().AddCheck<AdapterHealthCheck>("adapters");
        return services;
    }
}
