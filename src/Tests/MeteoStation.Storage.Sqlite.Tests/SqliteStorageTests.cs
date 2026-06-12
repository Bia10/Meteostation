using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite.Tests;

public class SqliteStorageTests : IDisposable
{
    private readonly string _dbPath;
    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteSchemaInitializer _initializer;

    public SqliteStorageTests()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"meteostation_test_{Guid.NewGuid()}.db");
        var options = Options.Create(new StorageOptions { ConnectionString = $"Data Source={_dbPath}" });
        _factory = new SqliteConnectionFactory(options);
        _initializer = new SqliteSchemaInitializer(_factory);
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath))
        {
            try
            {
                File.Delete(_dbPath);
            }
            catch { }
        }
    }

    [Test]
    public async Task CompleteStoreFlow_ShouldWorkCorrectly()
    {
        // 1. Initialize Schema
        await _initializer.InitializeAsync(CancellationToken.None);
        await Assert.That(File.Exists(_dbPath)).IsTrue();

        // 2. Test Reading Store
        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var endpoint = new SensorEndpoint("station_a", "living_room", "serial123", "ft232h", 0x76, SensorKind.Bme680);
        var reading = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow,
            1,
            23.5,
            45.2,
            1013.25,
            50000.0,
            11.2,
            9.5,
            85.0,
            1.5, // pressure trend (non-null)
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            250.0
        );

        await readingStore.AppendAsync(reading, CancellationToken.None);

        var latestAll = await readingStore.GetLatestForAllStationsAsync(CancellationToken.None);
        await Assert.That(latestAll).Count().IsEqualTo(1);
        await Assert.That(latestAll[0].Endpoint.StationId).IsEqualTo("station_a");
        await Assert.That(latestAll[0].PressureTrendHPa1h).IsEqualTo(1.5);

        var latest = await readingStore.GetLatestAsync("station_a", CancellationToken.None);
        await Assert.That(latest).IsNotNull();
        await Assert.That(latest!.Value.TemperatureC).IsEqualTo(23.5);

        // Test nullable pressure trend (null)
        var reading2 = new ProcessedWeatherReading(
            endpoint,
            DateTimeOffset.UtcNow.AddMinutes(5),
            2,
            24.0,
            46.0,
            1012.0,
            48000.0,
            12.0,
            10.0,
            80.0,
            null, // pressure trend (null)
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            260.0
        );
        await readingStore.AppendAsync(reading2, CancellationToken.None);

        var queried = await readingStore.QueryAsync(
            "station_a",
            DateTimeOffset.UtcNow.AddMinutes(-10),
            DateTimeOffset.UtcNow.AddMinutes(10),
            10,
            CancellationToken.None
        );
        await Assert.That(queried).Count().IsEqualTo(2);
        await Assert.That(queried[0].PressureTrendHPa1h).IsNull(); // latest is reading2 (descending)

        // Test health check
        var healthCheck = new StorageHealthCheck(_factory);
        var healthResult = await healthCheck.CheckHealthAsync(new HealthCheckContext());
        await Assert.That(healthResult.Status).IsEqualTo(HealthStatus.Healthy);

        // 3. Test Alert Store
        var alertStore = new SqliteAlertStore(_factory);
        var alert = new AlertEvent(
            0,
            "station_a",
            DateTimeOffset.UtcNow,
            AlertSeverity.Warning,
            "TempRule",
            "Temperature too high",
            24.0,
            23.0
        );
        await alertStore.AppendAsync(alert, CancellationToken.None);

        var alerts = await alertStore.GetRecentAsync(10, CancellationToken.None);
        await Assert.That(alerts).Count().IsEqualTo(1);
        await Assert.That(alerts[0].RuleName).IsEqualTo("TempRule");

        // 4. Test Status Store
        var statusStore = new SqliteStatusStore(_factory);
        var status = new SensorStatus(
            "station_a",
            "serial123",
            0x76,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            null,
            0,
            SensorState.Healthy
        );
        await statusStore.UpsertAsync(status, CancellationToken.None);

        var statuses = await statusStore.GetAllAsync(CancellationToken.None);
        await Assert.That(statuses).Count().IsEqualTo(1);
        await Assert.That(statuses[0].State).IsEqualTo(SensorState.Healthy);

        // 5. Test Retention Worker
        var workerOptions = Options.Create(
            new StorageOptions { ConnectionString = $"Data Source={_dbPath}", RetentionDays = 30 }
        );
        var worker = new StorageRetentionWorker(_factory, workerOptions, NullLogger<StorageRetentionWorker>.Instance);

        // Invoke CleanupOldData using reflection
        var cleanupMethod = typeof(StorageRetentionWorker).GetMethod(
            "CleanupOldData",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance
        );
        await Assert.That(cleanupMethod).IsNotNull();
        cleanupMethod!.Invoke(worker, null);
    }
}
