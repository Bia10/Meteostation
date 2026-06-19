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
        var endpoint = new SensorEndpoint(
            "station_a",
            "living_room",
            312.5,
            "serial123",
            "ft232h",
            0x76,
            SensorKind.Bme680
        );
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
        await Assert.That(latestAll[0].Endpoint.ElevationM).IsEqualTo(312.5);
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

        var missingAt = DateTimeOffset.UtcNow.AddSeconds(1);
        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                0x76,
                missingAt,
                statuses[0].LastSuccessUtc,
                missingAt,
                "Sensor not detected on I2C bus",
                2,
                SensorState.Missing
            ),
            CancellationToken.None
        );

        var failureStore = new SqliteFailureStore(_factory);
        var failures = await failureStore.GetRecentAsync(10, CancellationToken.None);
        await Assert.That(failures).Count().IsEqualTo(1);
        await Assert.That(failures[0].StationId).IsEqualTo("station_a");
        await Assert.That(failures[0].Category).IsEqualTo("Sensor detection");
        await Assert.That(failures[0].Message).IsEqualTo("Sensor not detected on I2C bus");
        await Assert.That(failures[0].ConsecutiveFailures).IsEqualTo(2);

        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                0x76,
                missingAt.AddSeconds(1),
                missingAt.AddSeconds(1),
                null,
                null,
                0,
                SensorState.Healthy
            ),
            CancellationToken.None
        );
        var recoveredStatuses = await statusStore.GetAllAsync(CancellationToken.None);
        await Assert.That(recoveredStatuses[0].State).IsEqualTo(SensorState.Healthy);
        await Assert.That(recoveredStatuses[0].LastErrorUtc).IsNull();
        await Assert.That(recoveredStatuses[0].LastError).IsNull();

        var queriedFailures = await failureStore.QueryAsync(
            "station_a",
            missingAt.AddMinutes(-1),
            missingAt.AddMinutes(1),
            10,
            CancellationToken.None
        );
        await Assert.That(queriedFailures).Count().IsEqualTo(1);
        await Assert.That(queriedFailures[0].I2cAddress).IsEqualTo((byte)0x76);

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

    [Test]
    public async Task AlertQueryAsync_ShouldFilterByStationAndRange(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var alertStore = new SqliteAlertStore(_factory);
        var now = DateTimeOffset.UtcNow;

        await alertStore.AppendAsync(
            new AlertEvent(0, "station_a", now.AddMinutes(-5), AlertSeverity.Warning, "RecentRule", "recent", 1, 2),
            cancellationToken
        );
        await alertStore.AppendAsync(
            new AlertEvent(
                0,
                "station_b",
                now.AddMinutes(-4),
                AlertSeverity.Critical,
                "OtherStationRule",
                "other",
                3,
                4
            ),
            cancellationToken
        );
        await alertStore.AppendAsync(
            new AlertEvent(0, "station_a", now.AddDays(-2), AlertSeverity.Info, "OldRule", "old", null, null),
            cancellationToken
        );

        var stationAlerts = await alertStore.QueryAsync(
            "station_a",
            now.AddHours(-1),
            now.AddMinutes(1),
            10,
            cancellationToken
        );

        await Assert.That(stationAlerts).Count().IsEqualTo(1);
        await Assert.That(stationAlerts[0].RuleName).IsEqualTo("RecentRule");

        var allRecentAlerts = await alertStore.QueryAsync(
            null,
            now.AddHours(-1),
            now.AddMinutes(1),
            10,
            cancellationToken
        );

        await Assert.That(allRecentAlerts).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Settings_ShouldPersistAndLoadRuntimeValues(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var startupOptions = Options.Create(
            new MeteoStationOptions
            {
                Acquisition = new AcquisitionOptions { DefaultPeriodMs = 2_000, DefaultI2cFrequencyKHz = 100 },
                Rules = new RuleOptions { FrostWarningC = 1.0, HighHumidityPercent = 70.0 },
                Ui = new UiOptions
                {
                    StatusSnapshotSeconds = 5,
                    ChartSnapshotSeconds = 1,
                    TextGlowEnabled = true,
                },
                Adapters =
                [
                    new AdapterOptions
                    {
                        Name = "inside",
                        Serial = "abc",
                        Sensors =
                        [
                            new SensorOptions
                            {
                                StationId = "inside",
                                Location = "lab",
                                Address = "0x76",
                            },
                        ],
                    },
                ],
            }
        );
        var settings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);

        await settings.ApplyAsync(
            new MeteoStationRuntimeSettings
            {
                Acquisition = new AcquisitionOptions { DefaultPeriodMs = 5_000, DefaultI2cFrequencyKHz = 400 },
                Rules = new RuleOptions { FrostWarningC = 3.5, HighHumidityPercent = 82.0 },
                Ui = new UiOptions
                {
                    StatusSnapshotSeconds = 2,
                    ChartSnapshotSeconds = 1,
                    TextGlowEnabled = false,
                },
                Adapters =
                [
                    new RuntimeAdapterSettings
                    {
                        Name = "inside",
                        Serial = "abc",
                        I2cFrequencyKHz = 400,
                        PeriodMs = 1_500,
                    },
                ],
            },
            cancellationToken
        );

        var reloadedSettings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);
        await reloadedSettings.InitializeAsync(cancellationToken);
        var current = reloadedSettings.Current;

        await Assert.That(current.Acquisition.DefaultPeriodMs).IsEqualTo(5_000);
        await Assert.That(current.Rules.FrostWarningC).IsEqualTo(3.5);
        await Assert.That(current.Ui.StatusSnapshotSeconds).IsEqualTo(2);
        await Assert.That(current.Ui.ChartSnapshotSeconds).IsEqualTo(1);
        await Assert.That(current.Ui.TextGlowEnabled).IsFalse();
        await Assert.That(current.Adapters).Count().IsEqualTo(1);
        await Assert.That(current.Adapters[0].I2cFrequencyKHz).IsEqualTo<uint?>(400);
        await Assert.That(current.Adapters[0].PeriodMs).IsEqualTo<int?>(1_500);

        current.Acquisition.DefaultPeriodMs = 1;
        current.Ui.StatusSnapshotSeconds = 1;
        current.Ui.TextGlowEnabled = true;
        current.Adapters[0].PeriodMs = 2;
        var protectedSnapshot = reloadedSettings.Current;

        await Assert.That(protectedSnapshot.Acquisition.DefaultPeriodMs).IsEqualTo(5_000);
        await Assert.That(protectedSnapshot.Ui.StatusSnapshotSeconds).IsEqualTo(2);
        await Assert.That(protectedSnapshot.Ui.TextGlowEnabled).IsFalse();
        await Assert.That(protectedSnapshot.Adapters[0].PeriodMs).IsEqualTo<int?>(1_500);
    }
}
