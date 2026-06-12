using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Pipeline;

public static class PipelineServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationPipeline(this IServiceCollection services)
    {
        services.AddSingleton<ITelemetryValidator, TelemetryValidator>();
        services.AddSingleton<ITelemetryEnricher, TelemetryEnricher>();
        services.AddSingleton<TelemetryPipeline>();
        return services;
    }
}
