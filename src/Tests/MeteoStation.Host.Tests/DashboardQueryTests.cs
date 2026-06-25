using MeteoStation.Abstractions.Acquisition;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using MeteoStation.Host.Queries;

namespace MeteoStation.Host.Tests;

public class DashboardQueryTests
{
    private sealed class EmptyReadingStore : IReadingStore
    {
        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<ProcessedWeatherReading[]>([]);

        public ValueTask<ProcessedWeatherReading?> GetLatestAsync(
            string stationId,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<ProcessedWeatherReading?>(null);

        public ValueTask<ProcessedWeatherReading[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<ProcessedWeatherReading[]>([]);

        public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
            string stationId,
            DateTimeOffset targetTime,
            TimeSpan maxDifference,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
    }

    private sealed class EmptyStatusStore : IStatusStore
    {
        public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult<SensorStatus[]>([]);
    }

    private sealed class FixedReadingStore(ProcessedWeatherReading[] latest) : IReadingStore
    {
        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(latest);

        public ValueTask<ProcessedWeatherReading?> GetLatestAsync(string stationId, CancellationToken cancellationToken)
        {
            for (int readingIndex = 0; readingIndex < latest.Length; readingIndex++)
            {
                if (latest[readingIndex].Endpoint.StationId == stationId)
                {
                    return ValueTask.FromResult<ProcessedWeatherReading?>(latest[readingIndex]);
                }
            }

            return ValueTask.FromResult<ProcessedWeatherReading?>(null);
        }

        public ValueTask<ProcessedWeatherReading[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<ProcessedWeatherReading[]>([]);

        public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
            string stationId,
            DateTimeOffset targetTime,
            TimeSpan maxDifference,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
    }

    private sealed class FixedStatusStore(SensorStatus[] statuses) : IStatusStore
    {
        public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(statuses);
    }

    private sealed class FakeFleetCoordinator : IAdapterFleetCoordinator
    {
        public HashSet<string> ActiveSerials { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, AdapterHardwareStatus> HardwareStatuses { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, AdapterReconnectStatus> ReconnectStatuses { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<string> GetActiveAdapterSerials() => [.. ActiveSerials];

        public bool IsAdapterActive(string serial) => ActiveSerials.Contains(serial);

        public AdapterReconnectStatus GetAdapterReconnectStatus(string serial) =>
            ReconnectStatuses.TryGetValue(serial, out var status) ? status : AdapterReconnectStatus.Idle;

        public AdapterRuntimeStatus GetAdapterRuntimeStatus(string serial) => default;

        public AdapterHardwareStatus GetAdapterHardwareStatus(string serial) =>
            HardwareStatuses.TryGetValue(serial, out var status) ? status : AdapterHardwareStatus.Unknown;

        public bool RequestAdapterReconnect(string serial) => false;
    }

    [Test]
    public async Task LoadAsync_ShouldSurfaceDetectedAdapter_WhenSensorIsUnavailable(
        CancellationToken cancellationToken
    )
    {
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "Spare Adapter",
                    Serial = "FTPMA1ON",
                    Sensors = [],
                },
            ],
        };
        var fleet = new FakeFleetCoordinator();
        fleet.HardwareStatuses["FTPMA1ON"] = new AdapterHardwareStatus(
            true,
            0,
            "sensor-unavailable",
            $"Adapter is connected, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}."
        );

        var view = await DashboardQuery.LoadAsync(
            options,
            new EmptyReadingStore(),
            new EmptyStatusStore(),
            fleet,
            cancellationToken
        );

        await Assert.That(view.AdapterCount).IsEqualTo(1);
        await Assert.That(view.ActiveAdapterCount).IsEqualTo(1);
        await Assert.That(view.Adapters[0].IsConnected).IsTrue();
        await Assert.That(view.Adapters[0].HardwareState).IsEqualTo("sensor-unavailable");
        await Assert.That(view.Adapters[0].HardwareLabel).IsEqualTo("BME680 unavailable");
        await Assert.That(view.Adapters[0].HardwareMessage).Contains(Bme680Hardware.SupportedAddressListLabel);
        await Assert.That(view.Adapters[0].Sensors).Count().IsEqualTo(0);
        await Assert.That(view.Adapters[0].ShowHardwareAlert).IsTrue();
        await Assert.That(view.Adapters[0].AttentionItemCount).IsEqualTo(1);
    }

    [Test]
    public async Task LoadAsync_ShouldSuppressHistoricalHardwareAndReconnectBadges_WhenSensorIsHealthy(
        CancellationToken cancellationToken
    )
    {
        var observedAtUtc = DateTimeOffset.UtcNow;
        const string AdapterSerial = "FT1LWXOI";
        const string StationId = "wired-bme680-01";
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "Desk Adapter",
                    Serial = AdapterSerial,
                    PeriodMs = 1_000,
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = StationId,
                            Location = "Desk",
                            Kind = Bme680Hardware.CanonicalKind,
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                        },
                    ],
                },
            ],
        };
        var fleet = new FakeFleetCoordinator();
        fleet.ActiveSerials.Add(AdapterSerial);
        fleet.HardwareStatuses[AdapterSerial] = new AdapterHardwareStatus(
            true,
            0,
            "sensor-unavailable",
            $"Adapter is connected, but no BME680 responded on {Bme680Hardware.SupportedAddressListLabel}."
        );
        fleet.ReconnectStatuses[AdapterSerial] = new AdapterReconnectStatus(
            "failed",
            observedAtUtc.AddSeconds(-10),
            observedAtUtc.AddSeconds(-5),
            "Reconnect attempt timed out before the next sample arrived."
        );

        var view = await DashboardQuery.LoadAsync(
            options,
            new FixedReadingStore([CreateReading(StationId, AdapterSerial, observedAtUtc)]),
            new FixedStatusStore([
                new SensorStatus(
                    StationId,
                    AdapterSerial,
                    Bme680Hardware.PrimaryI2cAddress,
                    observedAtUtc,
                    observedAtUtc,
                    null,
                    null,
                    0,
                    SensorState.Healthy
                ),
            ]),
            fleet,
            cancellationToken
        );

        await Assert.That(view.Adapters[0].ReportingSensorCount).IsEqualTo(1);
        await Assert.That(view.Adapters[0].ReconnectState).IsEqualTo("succeeded");
        await Assert.That(view.Adapters[0].ShowHardwareAlert).IsFalse();
        await Assert.That(view.Adapters[0].ShowReconnectBadge).IsFalse();
        await Assert.That(view.Adapters[0].AttentionItemCount).IsEqualTo(0);
    }

    [Test]
    public async Task LoadAsync_ShouldExcludeHistoricalStationsThatAreNoLongerConfigured(
        CancellationToken cancellationToken
    )
    {
        var observedAtUtc = DateTimeOffset.UtcNow;
        var options = new MeteoStationOptions
        {
            Adapters =
            [
                new AdapterOptions
                {
                    Name = "Desk Adapter",
                    Serial = "FT1LWXOI",
                    PeriodMs = 1_000,
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "auto-bme680-ft1lwxoi-76",
                            Location = "Desk",
                            Kind = Bme680Hardware.CanonicalKind,
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                        },
                    ],
                },
                new AdapterOptions
                {
                    Name = "Spare Adapter",
                    Serial = "FTPMA1ON",
                    PeriodMs = 1_000,
                    Sensors =
                    [
                        new SensorOptions
                        {
                            StationId = "auto-bme680-ftpma1on-76",
                            Location = "Desk",
                            Kind = Bme680Hardware.CanonicalKind,
                            Address = Bme680Hardware.FormatHexAddress(Bme680Hardware.PrimaryI2cAddress),
                        },
                    ],
                },
            ],
        };

        var view = await DashboardQuery.LoadAsync(
            options,
            new FixedReadingStore([
                CreateReading("auto-bme680-ft1lwxoi-76", "FT1LWXOI", observedAtUtc),
                CreateReading("auto-bme680-ftpma1on-76", "FTPMA1ON", observedAtUtc),
                CreateReading("wired-bme680-01", "FT1LWXOI", observedAtUtc.AddHours(-4)),
            ]),
            new EmptyStatusStore(),
            new FakeFleetCoordinator(),
            cancellationToken
        );

        await Assert.That(view.Stations).Count().IsEqualTo(2);
        await Assert.That(view.Stations[0].StationId).IsEqualTo("auto-bme680-ft1lwxoi-76");
        await Assert.That(view.Stations[1].StationId).IsEqualTo("auto-bme680-ftpma1on-76");
    }

    private static ProcessedWeatherReading CreateReading(
        string stationId,
        string adapterSerial,
        DateTimeOffset observedAtUtc
    ) =>
        new(
            new SensorEndpoint(
                stationId,
                "Desk",
                null,
                adapterSerial,
                "Desk Adapter",
                Bme680Hardware.PrimaryI2cAddress,
                SensorKind.Bme680
            ),
            observedAtUtc,
            1,
            29.6,
            56.0,
            999.7,
            50_000.0,
            11.0,
            9.5,
            82.0,
            null,
            ReadingFieldFlags.Temperature
                | ReadingFieldFlags.Humidity
                | ReadingFieldFlags.Pressure
                | ReadingFieldFlags.GasResistance,
            ReadingQuality.Good,
            false,
            2.0
        );
}
