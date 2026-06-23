using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Pipeline;

public static class PipelineServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationPipeline(this IServiceCollection services)
    {
        services.AddSingleton<ITelemetryValidator, TelemetryValidator>();
        services.AddSingleton<ITelemetryEnricher, TelemetryEnricher>();
        services.AddSingleton<ISensorAnomalyGate, SensorAnomalyGate>();
        services.AddSingleton<WeatherReadingEventBus>();
        services.AddSingleton<ITelemetryPipeline, TelemetryPipeline>();
        return services;
    }
}
