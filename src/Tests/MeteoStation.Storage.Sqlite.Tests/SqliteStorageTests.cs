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

public sealed class SqliteStorageTests : IDisposable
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
        _initializer.Dispose();
        DeleteIfExists(_dbPath);
        DeleteIfExists($"{_dbPath}-wal");
        DeleteIfExists($"{_dbPath}-shm");
        GC.SuppressFinalize(this);
    }

    [Test]
    public async Task CompleteStoreFlow_ShouldWorkCorrectly(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        await Assert.That(File.Exists(_dbPath)).IsTrue();

        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var endpoint = new SensorEndpoint(
            "station_a",
            "living_room",
            312.5,
            "serial123",
            "ft232h",
            Bme680Hardware.PrimaryI2cAddress,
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
            1.5,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            250.0
        );

        await readingStore.AppendAsync(reading, cancellationToken);

        var latestAll = await readingStore.GetLatestForAllStationsAsync(cancellationToken);
        await Assert.That(latestAll).Count().IsEqualTo(1);
        await Assert.That(latestAll[0].Endpoint.StationId).IsEqualTo("station_a");
        await Assert.That(latestAll[0].Endpoint.ElevationM).IsEqualTo(312.5);
        await Assert.That(latestAll[0].PressureTrendHPa1h).IsEqualTo(1.5);

        var latest = await readingStore.GetLatestAsync("station_a", cancellationToken);
        await Assert.That(latest).IsNotNull();
        await Assert.That(latest!.Value.TemperatureC).IsEqualTo(23.5);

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
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            260.0
        );
        await readingStore.AppendAsync(reading2, cancellationToken);

        var queried = await readingStore.QueryAsync(
            "station_a",
            DateTimeOffset.UtcNow.AddMinutes(-10),
            DateTimeOffset.UtcNow.AddMinutes(10),
            10,
            cancellationToken
        );
        await Assert.That(queried).Count().IsEqualTo(2);
        await Assert.That(queried[0].PressureTrendHPa1h).IsNull();

        var healthCheck = new StorageHealthCheck(_factory);
        var healthResult = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cancellationToken);
        await Assert.That(healthResult.Status).IsEqualTo(HealthStatus.Healthy);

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
        await alertStore.AppendAsync(alert, cancellationToken);

        var alerts = await alertStore.GetRecentAsync(10, cancellationToken);
        await Assert.That(alerts).Count().IsEqualTo(1);
        await Assert.That(alerts[0].RuleName).IsEqualTo("TempRule");

        var statusStore = new SqliteStatusStore(_factory);
        var status = new SensorStatus(
            "station_a",
            "serial123",
            Bme680Hardware.PrimaryI2cAddress,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow,
            null,
            null,
            0,
            SensorState.Healthy
        );
        await statusStore.UpsertAsync(status, cancellationToken);

        var statuses = await statusStore.GetAllAsync(cancellationToken);
        await Assert.That(statuses).Count().IsEqualTo(1);
        await Assert.That(statuses[0].State).IsEqualTo(SensorState.Healthy);

        var missingAt = DateTimeOffset.UtcNow.AddSeconds(1);
        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                missingAt,
                statuses[0].LastSuccessUtc,
                missingAt,
                "Sensor not detected on I2C bus",
                2,
                SensorState.Missing
            ),
            cancellationToken
        );

        var failureStore = new SqliteFailureStore(_factory);
        var failures = await failureStore.GetRecentAsync(10, cancellationToken);
        await Assert.That(failures).Count().IsEqualTo(1);
        await Assert.That(failures[0].StationId).IsEqualTo("station_a");
        await Assert.That(failures[0].Category).IsEqualTo("Sensor detection");
        await Assert.That(failures[0].Message).IsEqualTo("Sensor not detected on I2C bus");
        await Assert.That(failures[0].ConsecutiveFailures).IsEqualTo(2);

        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                missingAt.AddSeconds(1),
                missingAt.AddSeconds(1),
                null,
                null,
                0,
                SensorState.Healthy
            ),
            cancellationToken
        );
        var recoveredStatuses = await statusStore.GetAllAsync(cancellationToken);
        await Assert.That(recoveredStatuses[0].State).IsEqualTo(SensorState.Healthy);
        await Assert.That(recoveredStatuses[0].LastErrorUtc).IsNull();
        await Assert.That(recoveredStatuses[0].LastError).IsNull();

        var queriedFailures = await failureStore.QueryAsync(
            "station_a",
            missingAt.AddMinutes(-1),
            missingAt.AddMinutes(1),
            10,
            cancellationToken
        );
        await Assert.That(queriedFailures).Count().IsEqualTo(1);
        await Assert.That(queriedFailures[0].I2cAddress).IsEqualTo(Bme680Hardware.PrimaryI2cAddress);
    }

    [Test]
    public async Task StatusStore_ShouldCheckpointRecurringFailures_WithoutFloodingHistory(
        CancellationToken cancellationToken
    )
    {
        await _initializer.InitializeAsync(cancellationToken);

        var statusStore = new SqliteStatusStore(_factory);
        var failureStore = new SqliteFailureStore(_factory);
        DateTimeOffset observedAtUtc = DateTimeOffset.UtcNow;

        for (int consecutiveFailures = 1; consecutiveFailures <= 11; consecutiveFailures++)
        {
            await statusStore.UpsertAsync(
                new SensorStatus(
                    "station_a",
                    "serial123",
                    Bme680Hardware.PrimaryI2cAddress,
                    observedAtUtc.AddSeconds(consecutiveFailures),
                    null,
                    observedAtUtc.AddSeconds(consecutiveFailures),
                    "Sensor not detected on I2C bus",
                    consecutiveFailures,
                    SensorState.Offline
                ),
                cancellationToken
            );
        }

        var failures = await failureStore.GetRecentAsync(20, cancellationToken);

        await Assert.That(failures).Count().IsEqualTo(2);
        await Assert.That(failures[0].ConsecutiveFailures).IsEqualTo(10);
        await Assert.That(failures[1].ConsecutiveFailures).IsEqualTo(1);
    }

    [Test]
    public async Task StatusStore_ShouldDeduplicateInitialFailureHistory_WhenConcurrentWritersRace(
        CancellationToken cancellationToken
    )
    {
        await _initializer.InitializeAsync(cancellationToken);

        var statusStore = new SqliteStatusStore(_factory);
        var failureStore = new SqliteFailureStore(_factory);
        var observedAtUtc = DateTimeOffset.UtcNow;
        var tasks = new Task[8];

        for (int taskIndex = 0; taskIndex < tasks.Length; taskIndex++)
        {
            tasks[taskIndex] = statusStore
                .UpsertAsync(
                    new SensorStatus(
                        "station_a",
                        "serial123",
                        Bme680Hardware.PrimaryI2cAddress,
                        observedAtUtc,
                        null,
                        observedAtUtc,
                        "Sensor not detected on I2C bus",
                        1,
                        SensorState.Offline
                    ),
                    cancellationToken
                )
                .AsTask();
        }

        await Task.WhenAll(tasks);

        var failures = await failureStore.GetRecentAsync(20, cancellationToken);
        var statuses = await statusStore.GetAllAsync(cancellationToken);

        await Assert.That(failures).Count().IsEqualTo(1);
        await Assert.That(failures[0].ConsecutiveFailures).IsEqualTo(1);
        await Assert.That(statuses).Count().IsEqualTo(1);
        await Assert.That(statuses[0].State).IsEqualTo(SensorState.Offline);
    }

    [Test]
    public async Task InitializeAsync_ShouldRunSchemaMigrationOnce_WhenCalledConcurrently(
        CancellationToken cancellationToken
    )
    {
        using (var connection = _factory.CreateOpen())
        {
            connection.ExecuteNonQuery(
                """
CREATE TABLE weather_readings (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    station_id TEXT NOT NULL,
    location TEXT NOT NULL,
    adapter_serial TEXT NOT NULL,
    adapter_name TEXT NOT NULL,
    sensor_kind TEXT NOT NULL,
    i2c_address INTEGER NOT NULL,
    observed_at_utc TEXT NOT NULL,
    sample_index INTEGER NOT NULL,
    temperature_c REAL NOT NULL,
    humidity_percent REAL NOT NULL,
    pressure_hpa REAL NOT NULL,
    gas_resistance_ohms REAL NOT NULL,
    dew_point_c REAL NOT NULL,
    absolute_humidity_g_m3 REAL NOT NULL,
    pressure_trend_hpa_1h REAL NULL,
    read_duration_ms REAL NOT NULL,
    fields INTEGER NOT NULL,
    is_warmup INTEGER NOT NULL,
    quality TEXT NOT NULL
);
"""
            );
        }

        await Task.WhenAll(
            _initializer.InitializeAsync(cancellationToken).AsTask(),
            _initializer.InitializeAsync(cancellationToken).AsTask(),
            _initializer.InitializeAsync(cancellationToken).AsTask()
        );

        using var verificationConnection = _factory.CreateOpen();
        await Assert.That(HasColumn(verificationConnection, "weather_readings", "gas_score_percent")).IsTrue();
        await Assert.That(HasColumn(verificationConnection, "weather_readings", "elevation_m")).IsTrue();
    }

    [Test]
    public async Task InitializeAsync_ShouldCreateAlertTimeIndex(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);

        using var connection = _factory.CreateOpen();

        await Assert.That(HasIndex(connection, "ix_alert_events_time")).IsTrue();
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
    public async Task QueryChartAsync_ShouldSampleAcrossRangeAndKeepNewest(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var start = new DateTimeOffset(2026, 6, 21, 10, 0, 0, TimeSpan.Zero);

        for (int i = 0; i < 20; i++)
        {
            await readingStore.AppendAsync(CreateReading("station_a", start.AddMinutes(i), i), cancellationToken);
        }

        var latestRows = await readingStore.QueryAsync("station_a", start, start.AddMinutes(20), 5, cancellationToken);
        var chartRows = await readingStore.QueryChartAsync(
            "station_a",
            start,
            start.AddMinutes(20),
            5,
            cancellationToken
        );

        await Assert.That(latestRows).Count().IsEqualTo(5);
        await Assert.That(latestRows[0].ObservedAtUtc).IsEqualTo(start.AddMinutes(19));
        await Assert.That(latestRows[^1].ObservedAtUtc).IsEqualTo(start.AddMinutes(15));

        await Assert.That(chartRows).Count().IsEqualTo(5);
        await Assert.That(chartRows[0].ObservedAtUtc).IsEqualTo(start);
        await Assert.That(chartRows[^1].ObservedAtUtc).IsEqualTo(start.AddMinutes(19));
        await Assert.That(chartRows.Any(row => row.ObservedAtUtc == start.AddMinutes(5))).IsTrue();
        await Assert.That(chartRows.Any(row => row.ObservedAtUtc == start.AddMinutes(10))).IsTrue();
        await Assert.That(chartRows.Any(row => row.ObservedAtUtc == start.AddMinutes(15))).IsTrue();
    }

    [Test]
    public async Task QueryAsync_ShouldNotTreatNegativeLimitAsUnbounded(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var start = new DateTimeOffset(2026, 6, 21, 10, 0, 0, TimeSpan.Zero);

        for (int i = 0; i < 3; i++)
        {
            await readingStore.AppendAsync(CreateReading("station_a", start.AddMinutes(i), i), cancellationToken);
        }

        var rows = await readingStore.QueryAsync("station_a", start, start.AddMinutes(3), -1, cancellationToken);

        await Assert.That(rows).IsEmpty();
    }

    [Test]
    public async Task AlertAndFailureQueries_ShouldNotTreatNegativeLimitAsUnbounded(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var alertStore = new SqliteAlertStore(_factory);
        await alertStore.AppendAsync(
            new AlertEvent(0, "station_a", now, AlertSeverity.Warning, "RecentRule", "recent", 1, 2),
            cancellationToken
        );

        var statusStore = new SqliteStatusStore(_factory);
        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                now,
                now.AddMinutes(-1),
                now,
                "read failed",
                1,
                SensorState.Degraded
            ),
            cancellationToken
        );

        var failureStore = new SqliteFailureStore(_factory);
        var recentAlerts = await alertStore.GetRecentAsync(-1, cancellationToken);
        var queriedAlerts = await alertStore.QueryAsync(
            null,
            now.AddMinutes(-1),
            now.AddMinutes(1),
            -1,
            cancellationToken
        );
        var recentFailures = await failureStore.GetRecentAsync(-1, cancellationToken);
        var queriedFailures = await failureStore.QueryAsync(
            null,
            now.AddMinutes(-1),
            now.AddMinutes(1),
            -1,
            cancellationToken
        );

        await Assert.That(recentAlerts).IsEmpty();
        await Assert.That(queriedAlerts).IsEmpty();
        await Assert.That(recentFailures).IsEmpty();
        await Assert.That(queriedFailures).IsEmpty();
    }

    [Test]
    public async Task NullableStorageValues_ShouldRoundTripAsNull(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var alertStore = new SqliteAlertStore(_factory);
        var statusStore = new SqliteStatusStore(_factory);

        await readingStore.AppendAsync(CreateReading("station_a", now, 1), cancellationToken);
        await alertStore.AppendAsync(
            new AlertEvent(0, "station_a", now, AlertSeverity.Info, "NullRule", "nullable payload", null, null),
            cancellationToken
        );
        await statusStore.UpsertAsync(
            new SensorStatus(
                "station_a",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                null,
                null,
                null,
                null,
                0,
                SensorState.Healthy
            ),
            cancellationToken
        );

        var readings = await readingStore.QueryAsync(
            "station_a",
            now.AddMinutes(-1),
            now.AddMinutes(1),
            10,
            cancellationToken
        );
        var alerts = await alertStore.QueryAsync(
            "station_a",
            now.AddMinutes(-1),
            now.AddMinutes(1),
            10,
            cancellationToken
        );
        var statuses = await statusStore.GetAllAsync(cancellationToken);

        await Assert.That(readings).Count().IsEqualTo(1);
        await Assert.That(readings[0].Endpoint.ElevationM).IsNull();
        await Assert.That(readings[0].PressureTrendHPa1h).IsNull();
        await Assert.That(alerts).Count().IsEqualTo(1);
        await Assert.That(alerts[0].Value).IsNull();
        await Assert.That(alerts[0].Threshold).IsNull();
        await Assert.That(statuses).Count().IsEqualTo(1);
        await Assert.That(statuses[0].LastSeenUtc).IsNull();
        await Assert.That(statuses[0].LastSuccessUtc).IsNull();
        await Assert.That(statuses[0].LastErrorUtc).IsNull();
        await Assert.That(statuses[0].LastError).IsNull();
    }

    [Test]
    public async Task StringPool_ShouldBoundRetainedEntries(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var pool = new StringPool(maximumRetainedEntries: 2);

        string alpha = pool.GetOrAdd("alpha".AsSpan());
        string repeatedAlpha = pool.GetOrAdd("alpha".AsSpan());
        _ = pool.GetOrAdd("bravo".AsSpan());
        string overflowOne = pool.GetOrAdd("charlie".AsSpan());
        string overflowTwo = pool.GetOrAdd("charlie".AsSpan());

        await Assert.That(ReferenceEquals(alpha, repeatedAlpha)).IsTrue();
        await Assert.That(pool.RetainedCount).IsEqualTo(2);
        await Assert.That(ReferenceEquals(overflowOne, overflowTwo)).IsFalse();
    }

    [Test]
    public async Task CleanupOldData_ShouldDeleteExpiredRowsAndKeepRecentRows(CancellationToken cancellationToken)
    {
        await _initializer.InitializeAsync(cancellationToken);
        var readingStore = new SqliteReadingStore(_factory, _initializer);
        var alertStore = new SqliteAlertStore(_factory);
        var statusStore = new SqliteStatusStore(_factory);
        var failureStore = new SqliteFailureStore(_factory);
        var now = DateTimeOffset.UtcNow;
        var old = now.AddDays(-40);
        var recent = now.AddDays(-5);

        await readingStore.AppendAsync(CreateReading("old_station", old, 1), cancellationToken);
        await readingStore.AppendAsync(CreateReading("recent_station", recent, 2), cancellationToken);
        await alertStore.AppendAsync(
            new AlertEvent(0, "old_station", old, AlertSeverity.Warning, "OldRule", "old", 1, 2),
            cancellationToken
        );
        await alertStore.AppendAsync(
            new AlertEvent(0, "recent_station", recent, AlertSeverity.Warning, "RecentRule", "recent", 1, 2),
            cancellationToken
        );
        await statusStore.UpsertAsync(
            new SensorStatus(
                "old_station",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                old,
                old,
                old,
                "old failure",
                1,
                SensorState.Degraded
            ),
            cancellationToken
        );
        await statusStore.UpsertAsync(
            new SensorStatus(
                "recent_station",
                "serial123",
                Bme680Hardware.PrimaryI2cAddress,
                recent,
                recent,
                recent,
                "recent failure",
                1,
                SensorState.Degraded
            ),
            cancellationToken
        );

        var workerOptions = Options.Create(
            new StorageOptions { ConnectionString = $"Data Source={_dbPath}", RetentionDays = 30 }
        );
        var worker = new StorageRetentionWorker(_factory, workerOptions, NullLogger<StorageRetentionWorker>.Instance);

        worker.CleanupOldData(cancellationToken);

        var readings = await readingStore.QueryAsync(null, now.AddDays(-60), now.AddDays(1), 10, cancellationToken);
        var alerts = await alertStore.QueryAsync(null, now.AddDays(-60), now.AddDays(1), 10, cancellationToken);
        var failures = await failureStore.QueryAsync(null, now.AddDays(-60), now.AddDays(1), 10, cancellationToken);

        await Assert.That(readings).Count().IsEqualTo(1);
        await Assert.That(readings[0].Endpoint.StationId).IsEqualTo("recent_station");
        await Assert.That(alerts).Count().IsEqualTo(1);
        await Assert.That(alerts[0].RuleName).IsEqualTo("RecentRule");
        await Assert.That(failures).Count().IsEqualTo(1);
        await Assert.That(failures[0].StationId).IsEqualTo("recent_station");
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
                                Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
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

    [Test]
    public async Task Settings_ShouldPersistDiscoveredAdapterRuntimeValues_WhenStartupAdaptersAreEmpty(
        CancellationToken cancellationToken
    )
    {
        await _initializer.InitializeAsync(cancellationToken);
        var startupOptions = Options.Create(
            new MeteoStationOptions
            {
                Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true },
                Rules = new RuleOptions { FrostWarningC = 1.0, HighHumidityPercent = 70.0 },
                Ui = new UiOptions
                {
                    StatusSnapshotSeconds = 5,
                    ChartSnapshotSeconds = 1,
                    TextGlowEnabled = true,
                },
                Adapters = [],
            }
        );
        var settings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);

        await settings.ApplyAsync(
            new MeteoStationRuntimeSettings
            {
                Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true },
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
                        Name = "FT232H FTA1",
                        Serial = "FTA1",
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

        await Assert.That(current.Adapters).Count().IsEqualTo(1);
        await Assert.That(current.Adapters[0].Name).IsEqualTo("FT232H FTA1");
        await Assert.That(current.Adapters[0].Serial).IsEqualTo("FTA1");
        await Assert.That(current.Adapters[0].I2cFrequencyKHz).IsEqualTo<uint?>(400);
        await Assert.That(current.Adapters[0].PeriodMs).IsEqualTo<int?>(1_500);
    }

    [Test]
    public async Task Settings_ShouldUsePersistedAutoDiscoveryFlag_WhenNormalizingRuntimeAdapters(
        CancellationToken cancellationToken
    )
    {
        await _initializer.InitializeAsync(cancellationToken);
        var startupOptions = Options.Create(
            new MeteoStationOptions
            {
                Acquisition = new AcquisitionOptions { AutoDiscoverHardware = false },
                Rules = new RuleOptions { FrostWarningC = 1.0, HighHumidityPercent = 70.0 },
                Ui = new UiOptions
                {
                    StatusSnapshotSeconds = 5,
                    ChartSnapshotSeconds = 1,
                    TextGlowEnabled = true,
                },
                Adapters = [],
            }
        );
        var settings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);

        await settings.ApplyAsync(
            new MeteoStationRuntimeSettings
            {
                Acquisition = new AcquisitionOptions { AutoDiscoverHardware = true },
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
                        Name = "FT232H FTA1",
                        Serial = "FTA1",
                        I2cFrequencyKHz = 400,
                        PeriodMs = 1_500,
                    },
                ],
            },
            cancellationToken
        );

        var current = settings.Current;

        await Assert.That(current.Acquisition.AutoDiscoverHardware).IsTrue();
        await Assert.That(current.Adapters).Count().IsEqualTo(1);
        await Assert.That(current.Adapters[0].Serial).IsEqualTo("FTA1");
    }

    [Test]
    public async Task Settings_LoadAsync_ShouldInitializeStoreOnFirstUse(CancellationToken cancellationToken)
    {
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
                Adapters = [],
            }
        );
        var settings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);

        MeteoStationRuntimeSettings loaded = await settings.LoadAsync(cancellationToken);

        await Assert.That(File.Exists(_dbPath)).IsTrue();
        await Assert.That(loaded.Acquisition.DefaultPeriodMs).IsEqualTo(2_000);
        await Assert.That(settings.Current.Acquisition.DefaultPeriodMs).IsEqualTo(2_000);
    }

    [Test]
    public async Task Settings_ApplyAsync_ShouldNotKeepMutableReferencesFromCaller(CancellationToken cancellationToken)
    {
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
                                Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                            },
                        ],
                    },
                ],
            }
        );
        var settings = new SqliteMeteoStationSettings(_factory, _initializer, startupOptions);
        var runtimeSettings = new MeteoStationRuntimeSettings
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
        };

        await settings.ApplyAsync(runtimeSettings, cancellationToken);

        runtimeSettings.Acquisition.DefaultPeriodMs = 123;
        runtimeSettings.Rules.FrostWarningC = 99.0;
        runtimeSettings.Ui.TextGlowEnabled = true;
        runtimeSettings.Adapters[0].PeriodMs = 777;

        MeteoStationRuntimeSettings current = settings.Current;

        await Assert.That(current.Acquisition.DefaultPeriodMs).IsEqualTo(5_000);
        await Assert.That(current.Rules.FrostWarningC).IsEqualTo(3.5);
        await Assert.That(current.Ui.TextGlowEnabled).IsFalse();
        await Assert.That(current.Adapters[0].PeriodMs).IsEqualTo<int?>(1_500);
    }

    private static void DeleteIfExists(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static ProcessedWeatherReading CreateReading(string stationId, DateTimeOffset observedAt, int sampleIndex)
    {
        var endpoint = new SensorEndpoint(
            stationId,
            "lab",
            null,
            "serial123",
            "ft232h",
            Bme680Hardware.PrimaryI2cAddress,
            SensorKind.Bme680
        );

        return new ProcessedWeatherReading(
            endpoint,
            observedAt,
            sampleIndex,
            20.0 + sampleIndex,
            45.0,
            1013.25,
            50_000.0,
            11.0,
            9.5,
            85.0,
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            250.0
        );
    }

    private static bool HasColumn(CsSqlite.SqliteConnection connection, string tableName, string columnName)
    {
        using var command = connection.CreateCommand($"""PRAGMA table_info({tableName});""");
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasIndex(CsSqlite.SqliteConnection connection, string indexName)
    {
        using var command = connection.CreateCommand(
            "SELECT 1 FROM sqlite_master WHERE type = 'index' AND name = $name;"
        );
        command.Parameters.Add("$name", indexName);
        using var reader = command.ExecuteReader();
        return reader.Read();
    }
}
