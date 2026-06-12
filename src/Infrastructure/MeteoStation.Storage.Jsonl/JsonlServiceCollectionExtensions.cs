using MeteoStation.Abstractions.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Storage.Jsonl;

public static class JsonlServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationJsonlFallback(this IServiceCollection services)
    {
        services.AddSingleton<IFallbackReadingStore, JsonlFallbackWriter>();
        return services;
    }
}
