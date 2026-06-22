using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZLogger;

namespace MeteoStation.Storage.Sqlite;

public sealed class StorageRetentionWorker(
    SqliteConnectionFactory factory,
    IOptions<StorageOptions> options,
    ILogger<StorageRetentionWorker> logger
) : BackgroundService
{
    private readonly SqliteConnectionFactory _factory = factory;
    private readonly StorageOptions _options = options.Value;
    private readonly ILogger<StorageRetentionWorker> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.ZLogInformation($"SQLite storage retention worker started. Running every 24 hours.");

        try
        {
            // Initial delay to allow the application to startup and initialize the database schema.
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

            using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    CleanupOldData(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.ZLogError(ex, $"Error occurred during SQLite database retention cleanup.");
                }

                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
    }

    internal void CleanupOldData(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_options.RetentionDays <= 0)
        {
            _logger.ZLogInformation($"Database retention policy is disabled (RetentionDays <= 0).");
            return;
        }

        _logger.ZLogInformation($"Starting database retention cleanup (RetentionDays = {_options.RetentionDays})...");

        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddDays(-_options.RetentionDays);
        string cutoffStr = cutoff.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

        using var connection = _factory.CreateOpen();

        DeleteOldRows(
            connection,
            "DELETE FROM weather_readings WHERE observed_at_utc < $cutoff;",
            cutoffStr,
            "weather readings",
            cancellationToken
        );
        DeleteOldRows(
            connection,
            "DELETE FROM alert_events WHERE observed_at_utc < $cutoff;",
            cutoffStr,
            "alert events",
            cancellationToken
        );
        DeleteOldRows(
            connection,
            "DELETE FROM failure_events WHERE observed_at_utc < $cutoff;",
            cutoffStr,
            "failure events",
            cancellationToken
        );
    }

    private void DeleteOldRows(
        SqliteConnection connection,
        string deleteStatement,
        string cutoffStr,
        string entityName,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var command = connection.CreateCommand(deleteStatement);
        command.Parameters.Add("$cutoff", cutoffStr);
        int deleted = command.ExecuteNonQuery();
        if (deleted > 0)
        {
            _logger.ZLogInformation($"Deleted {deleted} old {entityName}.");
        }
    }
}
