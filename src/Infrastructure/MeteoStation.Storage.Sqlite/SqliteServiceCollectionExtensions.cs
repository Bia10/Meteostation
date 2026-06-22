using MeteoStation.Abstractions.Storage;
using MeteoStation.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MeteoStation.Storage.Sqlite;

public static class SqliteServiceCollectionExtensions
{
    public static IServiceCollection AddMeteoStationSqliteStorage(this IServiceCollection services)
    {
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<SqliteSchemaInitializer>();
        services.AddSingleton<IReadingStore, SqliteReadingStore>();
        services.AddSingleton<IAlertStore, SqliteAlertStore>();
        services.AddSingleton<IStatusStore, SqliteStatusStore>();
        services.AddSingleton<IFailureStore, SqliteFailureStore>();
        services.AddSingleton<IMeteoStationSettings, SqliteMeteoStationSettings>();
        services.AddHealthChecks().AddCheck<StorageHealthCheck>("storage", tags: ["ready"]);
        services.AddHostedService<StorageRetentionWorker>();
        return services;
    }
}
