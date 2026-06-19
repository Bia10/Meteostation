using System;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MeteoStation.Storage.Sqlite;

public sealed class StorageHealthCheck : IHealthCheck
{
    private readonly SqliteConnectionFactory _factory;

    public StorageHealthCheck(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var connection = _factory.Create();
            connection.OpenAndConfigure();
            using var command = connection.CreateCommand("SELECT 1;");
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                _ = reader.GetInt(0);
                return Task.FromResult(HealthCheckResult.Healthy("Database is connected."));
            }
            return Task.FromResult(HealthCheckResult.Unhealthy("Database connection check returned no rows."));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Database connection check failed.", ex));
        }
    }
}
