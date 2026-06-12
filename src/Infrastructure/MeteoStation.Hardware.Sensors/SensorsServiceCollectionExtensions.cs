using MeteoStation.Abstractions.Hardware;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Hardware.Sensors;

public static class SensorsServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationSensors(this IServiceCollection services)
    {
        services.AddSingleton<IWeatherSensorFactory, WeatherSensorFactory>();
        return services;
    }
}
