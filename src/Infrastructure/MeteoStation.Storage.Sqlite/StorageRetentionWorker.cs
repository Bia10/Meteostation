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

public sealed class StorageRetentionWorker : BackgroundService
{
    private readonly SqliteConnectionFactory _factory;
    private readonly StorageOptions _options;
    private readonly ILogger<StorageRetentionWorker> _logger;

    public StorageRetentionWorker(
        SqliteConnectionFactory factory,
        IOptions<StorageOptions> options,
        ILogger<StorageRetentionWorker> logger
    )
    {
        _factory = factory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.ZLogInformation($"SQLite storage retention worker started. Running every 24 hours.");

        try
        {
            // Initial delay to allow the application to startup and initialize the database schema.
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                CleanupOldData();
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"Error occurred during SQLite database retention cleanup.");
            }

            await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
        }
    }

    private void CleanupOldData()
    {
        if (_options.RetentionDays <= 0)
        {
            _logger.ZLogInformation($"Database retention policy is disabled (RetentionDays <= 0).");
            return;
        }

        _logger.ZLogInformation($"Starting database retention cleanup (RetentionDays = {_options.RetentionDays})...");

        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddDays(-_options.RetentionDays);
        string cutoffStr = cutoff.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

        using var connection = _factory.Create();
        connection.OpenAndConfigure();

        // Delete old weather readings
        using (var command = connection.CreateCommand("DELETE FROM weather_readings WHERE observed_at_utc < $cutoff;"))
        {
            command.Parameters.Add("$cutoff", cutoffStr);
            int deleted = command.ExecuteNonQuery();
            if (deleted > 0)
            {
                _logger.ZLogInformation($"Deleted {deleted} old weather readings.");
            }
        }

        // Delete old alert events
        using (var command = connection.CreateCommand("DELETE FROM alert_events WHERE observed_at_utc < $cutoff;"))
        {
            command.Parameters.Add("$cutoff", cutoffStr);
            int deleted = command.ExecuteNonQuery();
            if (deleted > 0)
            {
                _logger.ZLogInformation($"Deleted {deleted} old alert events.");
            }
        }

        using (var command = connection.CreateCommand("DELETE FROM failure_events WHERE observed_at_utc < $cutoff;"))
        {
            command.Parameters.Add("$cutoff", cutoffStr);
            int deleted = command.ExecuteNonQuery();
            if (deleted > 0)
            {
                _logger.ZLogInformation($"Deleted {deleted} old failure events.");
            }
        }
    }
}
