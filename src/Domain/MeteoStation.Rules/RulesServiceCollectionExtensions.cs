using MeteoStation.Abstractions.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Rules;

public static class RulesServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationRules(this IServiceCollection services)
    {
        services.AddSingleton<IWeatherRule, FrostRule>();
        services.AddSingleton<IWeatherRule, HighHumidityRule>();
        services.AddSingleton<IWeatherRule, PressureDropRule>();
        services.AddSingleton<IWeatherRule, SensorWarmupRule>();
        return services;
    }
}
