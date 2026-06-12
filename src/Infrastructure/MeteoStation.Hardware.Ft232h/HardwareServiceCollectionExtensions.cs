using MeteoStation.Abstractions.Hardware;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Hardware.Ft232h;

public static class HardwareServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationHardware(this IServiceCollection services)
    {
        services.AddSingleton<Ft232hEnumerator>();
        services.AddSingleton<IAdapterHardwareProvider, Ft232hHardwareProvider>();
        return services;
    }
}
