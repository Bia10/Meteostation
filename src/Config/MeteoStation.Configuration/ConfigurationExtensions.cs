using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MeteoStation.Configuration;

public static class ConfigurationExtensions
{
    public static IServiceCollection AddMeteoStationConfiguration(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.Configure<MeteoStationOptions>(configuration.GetSection("MeteoStation"));
        services.Configure<StorageOptions>(configuration.GetSection("MeteoStation:Storage"));
        services.Configure<AcquisitionOptions>(configuration.GetSection("MeteoStation:Acquisition"));
        services.Configure<RuleOptions>(configuration.GetSection("MeteoStation:Rules"));
        services.Configure<UiOptions>(configuration.GetSection("MeteoStation:Ui"));
        services.Configure<SecurityOptions>(configuration.GetSection("MeteoStation:Security"));
        services.AddSingleton<IValidateOptions<MeteoStationOptions>, MeteoStationOptionsValidator>();
        services.AddOptions<MeteoStationOptions>().ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MeteoStationOptions>>().Value);
        return services;
    }
}
