using System;
using System.Collections.Generic;
using System.Device.I2c;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Acquisition;
using MeteoStation.Configuration;
using MeteoStation.Pipeline;
using MeteoStation.Storage.Jsonl;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MeteoStation.Acquisition.Tests;

public class AcquisitionTests
{
    private class FakeI2cDevice : I2cDevice
    {
        public override I2cConnectionSettings ConnectionSettings => new(0, 0x76);

        public override void Read(Span<byte> buffer) { }

        public override byte ReadByte() => 0;

        public override void Write(ReadOnlySpan<byte> buffer) { }

        public override void WriteByte(byte value) { }

        public override void WriteRead(ReadOnlySpan<byte> writeBuffer, Span<byte> readBuffer)
        {
            if (writeBuffer.Length > 0 && writeBuffer[0] == 0xD0 && readBuffer.Length > 0)
            {
                readBuffer[0] = 0x61;
            }
        }
    }

    private class FakeAdapterDevice : IAdapterDevice
    {
        public string Serial { get; set; } = "123456";
        public string Description { get; set; } = "Mock Adapter";
        public uint I2cBusFrequencyKbps { get; set; } = 400;

        public bool Disposed { get; private set; }
        public int ResetCount { get; private set; }

        public I2cDevice CreateI2cDevice(I2cConnectionSettings settings)
        {
            return new FakeI2cDevice();
        }

        public void ResetController()
        {
            ResetCount++;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private class FakeSensor : II2cWeatherSensor
    {
        public SensorEndpoint Endpoint { get; set; }
        public FakeAdapterDevice? Device { get; set; }
        public bool Initialized { get; private set; }
        public bool Disposed { get; private set; }
        public int InitializeCount { get; private set; }
        public int ReinitializeCount { get; private set; }
        public int FailInitializesRemaining { get; set; }
        public uint? MaximumStartupFrequencyKHz { get; set; }
        public int RequiredControllerResetCount { get; set; }
        public int ReadCount { get; private set; }

        public ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
            InitializeCount++;
            ThrowIfBusIsTooFast();
            if (FailInitializesRemaining > 0)
            {
                FailInitializesRemaining--;
                throw new IOException("Sensor did not ACK.");
            }

            Initialized = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask<ValueResult<RawBme680Reading, SensorReadError>> ReadAsync(CancellationToken cancellationToken)
        {
            ReadCount++;
            var raw = new RawBme680Reading(
                DateTimeOffset.UtcNow,
                22.0,
                40.0,
                1013.25,
                60000,
                ReadingFieldFlags.Temperature | ReadingFieldFlags.Humidity | ReadingFieldFlags.Pressure,
                10.0
            );
            return ValueTask.FromResult(ValueResult.Ok<RawBme680Reading, SensorReadError>(raw));
        }

        public ValueTask ReinitializeAsync(CancellationToken cancellationToken)
        {
            ReinitializeCount++;
            ThrowIfBusIsTooFast();
            Initialized = true;
            return ValueTask.CompletedTask;
        }

        private void ThrowIfBusIsTooFast()
        {
            if (Device?.ResetCount < RequiredControllerResetCount)
            {
                throw new IOException("Adapter controller is wedged.");
            }

            if (
                MaximumStartupFrequencyKHz is uint maximumFrequencyKHz
                && Device?.I2cBusFrequencyKbps > maximumFrequencyKHz
            )
            {
                throw new IOException($"Bus frequency {Device.I2cBusFrequencyKbps} kHz is too fast.");
            }
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private class FakeSensorFactory : IWeatherSensorFactory
    {
        public FakeSensor Sensor { get; } = new FakeSensor();
        public bool DetectsSensor { get; set; } = true;

        public bool TryDetect(IAdapterDevice adapter, byte address) => DetectsSensor;

        public II2cWeatherSensor CreateSensor(IAdapterDevice adapter, SensorEndpoint endpoint)
        {
            Sensor.Endpoint = endpoint;
            Sensor.Device = (FakeAdapterDevice)adapter;
            return Sensor;
        }
    }

    private class FakeStatusStore : IStatusStore
    {
        public List<SensorStatus> Statuses { get; } = new();

        public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken)
        {
            Statuses.Add(status);
            return ValueTask.CompletedTask;
        }

        public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Statuses.ToArray());
    }

    private class FakeReadingStore : IReadingStore
    {
        private readonly Lock _gate = new();
        private readonly List<ProcessedWeatherReading> _readings = [];

        public List<ProcessedWeatherReading> Readings
        {
            get
            {
                lock (_gate)
                {
                    return [.. _readings];
                }
            }
        }

        public int ReadingCount
        {
            get
            {
                lock (_gate)
                {
                    return _readings.Count;
                }
            }
        }

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _readings.Add(reading);
            }

            return ValueTask.CompletedTask;
        }

        public ValueTask<ProcessedWeatherReading[]> GetLatestForAllStationsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Readings.ToArray());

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
        ) => ValueTask.FromResult(Readings.ToArray());

        public ValueTask<(double PressureHPa, DateTimeOffset ObservedAtUtc)?> GetClosestPressureReadingAsync(
            string stationId,
            DateTimeOffset targetTime,
            TimeSpan maxDifference,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<(double PressureHPa, DateTimeOffset ObservedAtUtc)?>(null);
    }

    private class FakeFallbackWriter : IFallbackReadingStore
    {
        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private static async ValueTask RunWorkerUntilReadingAsync(
        AdapterWorker worker,
        FakeReadingStore readingStore,
        CancellationToken cancellationToken
    )
    {
        using var cts = new CancellationTokenSource();
        var runTask = worker.RunAsync(cts.Token);
        try
        {
            await WaitUntilAsync(() => readingStore.ReadingCount > 0 || runTask.IsCompleted, cancellationToken);
            if (runTask.IsCompleted)
            {
                await runTask;
            }
        }
        finally
        {
            cts.Cancel();
            try
            {
                await runTask;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }

            await worker.DisposeAsync();
        }
    }

    private static async ValueTask WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        DateTimeOffset timeoutAtUtc = DateTimeOffset.UtcNow.AddSeconds(2);
        while (!condition())
        {
            if (DateTimeOffset.UtcNow >= timeoutAtUtc)
            {
                throw new TimeoutException("Timed out waiting for acquisition worker progress.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }

    [Test]
    public async Task AdapterWorker_ShouldInitializeAndPollSensors(CancellationToken cancellationToken)
    {
        // Arrange
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            PeriodMs = 10,
            Sensors =
            [
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                    ElevationM = 215.0,
                },
            ],
        };
        var acquisition = new AcquisitionOptions
        {
            DefaultPeriodMs = 10,
            DefaultI2cFrequencyKHz = 100,
            WarmupSeconds = 0,
        };

        var device = new FakeAdapterDevice();
        var sensorFactory = new FakeSensorFactory();
        var statusStore = new FakeStatusStore();
        var readingStore = new FakeReadingStore();
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        using var limiter = new AdapterConcurrencyLimiter(1);
        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            limiter,
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        await RunWorkerUntilReadingAsync(worker, readingStore, cancellationToken);

        // Assert
        await Assert.That(sensorFactory.Sensor.Initialized).IsTrue();
        await Assert.That(sensorFactory.Sensor.ReadCount).IsGreaterThan(0);
        await Assert.That(sensorFactory.Sensor.Disposed).IsTrue();
        await Assert.That(device.Disposed).IsTrue();
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(readingStore.Readings[0].Endpoint.StationId).IsEqualTo("station1");
        await Assert.That(readingStore.Readings[0].Endpoint.ElevationM).IsEqualTo(215.0);
    }

    [Test]
    public async Task AdapterWorker_ShouldResetAndRetrySensor_WhenScanAndFirstInitializeFail(
        CancellationToken cancellationToken
    )
    {
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            PeriodMs = 10,
            Sensors =
            [
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                    ElevationM = 215.0,
                },
            ],
        };
        var acquisition = new AcquisitionOptions
        {
            DefaultPeriodMs = 10,
            DefaultI2cFrequencyKHz = 100,
            WarmupSeconds = 0,
        };

        var device = new FakeAdapterDevice();
        var sensorFactory = new FakeSensorFactory { DetectsSensor = false };
        sensorFactory.Sensor.FailInitializesRemaining = 1;
        var statusStore = new FakeStatusStore();
        var readingStore = new FakeReadingStore();
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        using var limiter = new AdapterConcurrencyLimiter(1);
        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            limiter,
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        await RunWorkerUntilReadingAsync(worker, readingStore, cancellationToken);

        await Assert.That(sensorFactory.Sensor.InitializeCount).IsGreaterThan(1);
        await Assert.That(sensorFactory.Sensor.ReadCount).IsGreaterThan(0);
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(statusStore.Statuses[^1].State).IsEqualTo(SensorState.Healthy);
    }

    [Test]
    public async Task AdapterWorker_ShouldFallbackI2cSpeed_WhenHighSpeedStartupFails(
        CancellationToken cancellationToken
    )
    {
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            I2cFrequencyKHz = 3_400,
            PeriodMs = 10,
            Sensors =
            [
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                    ElevationM = 215.0,
                },
            ],
        };
        var acquisition = new AcquisitionOptions
        {
            DefaultPeriodMs = 10,
            DefaultI2cFrequencyKHz = 100,
            WarmupSeconds = 0,
        };

        var device = new FakeAdapterDevice();
        var sensorFactory = new FakeSensorFactory();
        sensorFactory.Sensor.MaximumStartupFrequencyKHz = 400;
        var statusStore = new FakeStatusStore();
        var readingStore = new FakeReadingStore();
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        using var limiter = new AdapterConcurrencyLimiter(1);
        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            limiter,
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        await RunWorkerUntilReadingAsync(worker, readingStore, cancellationToken);

        await Assert.That(sensorFactory.Sensor.InitializeCount).IsGreaterThan(1);
        await Assert.That(device.I2cBusFrequencyKbps).IsEqualTo(400u);
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(statusStore.Statuses[^1].State).IsEqualTo(SensorState.Healthy);
    }

    [Test]
    public async Task AdapterWorker_ShouldPreferFastModePlusFallback_WhenHighSpeedStartupFails(
        CancellationToken cancellationToken
    )
    {
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            I2cFrequencyKHz = 3_400,
            PeriodMs = 10,
            Sensors =
            [
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                    ElevationM = 215.0,
                },
            ],
        };
        var acquisition = new AcquisitionOptions
        {
            DefaultPeriodMs = 10,
            DefaultI2cFrequencyKHz = 100,
            WarmupSeconds = 0,
        };

        var device = new FakeAdapterDevice();
        var sensorFactory = new FakeSensorFactory();
        sensorFactory.Sensor.MaximumStartupFrequencyKHz = 1_000;
        var statusStore = new FakeStatusStore();
        var readingStore = new FakeReadingStore();
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        using var limiter = new AdapterConcurrencyLimiter(1);
        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            limiter,
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        await RunWorkerUntilReadingAsync(worker, readingStore, cancellationToken);

        await Assert.That(sensorFactory.Sensor.InitializeCount).IsGreaterThan(1);
        await Assert.That(device.I2cBusFrequencyKbps).IsEqualTo(1_000u);
        await Assert.That(worker.ActiveI2cFrequencyKHz).IsEqualTo(1_000u);
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(statusStore.Statuses[^1].State).IsEqualTo(SensorState.Healthy);
    }

    [Test]
    public async Task AdapterWorker_ShouldResetController_WhenI2cRecoveryFailsBeforeReset(
        CancellationToken cancellationToken
    )
    {
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            PeriodMs = 10,
            Sensors =
            [
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                    ElevationM = 215.0,
                },
            ],
        };
        var acquisition = new AcquisitionOptions
        {
            DefaultPeriodMs = 10,
            DefaultI2cFrequencyKHz = 100,
            WarmupSeconds = 0,
        };

        var device = new FakeAdapterDevice();
        var sensorFactory = new FakeSensorFactory();
        sensorFactory.Sensor.RequiredControllerResetCount = 2;
        var statusStore = new FakeStatusStore();
        var readingStore = new FakeReadingStore();
        using var readingEvents = new WeatherReadingEventBus();

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            readingEvents,
            NullLogger<TelemetryPipeline>.Instance
        );

        using var limiter = new AdapterConcurrencyLimiter(1);
        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            limiter,
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        await RunWorkerUntilReadingAsync(worker, readingStore, cancellationToken);

        await Assert.That(device.ResetCount).IsEqualTo(2);
        await Assert.That(sensorFactory.Sensor.InitializeCount).IsGreaterThan(1);
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(statusStore.Statuses[^1].State).IsEqualTo(SensorState.Healthy);
    }

    [Test]
    public async Task AdapterConcurrencyLimiter_ShouldQueueUntilLeaseIsReleased(CancellationToken cancellationToken)
    {
        using var limiter = new AdapterConcurrencyLimiter(1);
        using var firstLease = await limiter.EnterAsync(cancellationToken);

        var queuedLeaseTask = limiter.EnterAsync(cancellationToken).AsTask();

        await Assert.That(queuedLeaseTask.IsCompleted).IsFalse();

        firstLease.Dispose();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        using var secondLease = await queuedLeaseTask.WaitAsync(timeout.Token);
        await Assert.That(queuedLeaseTask.IsCompletedSuccessfully).IsTrue();
    }

    [Test]
    public async Task AdapterConcurrencyLimiter_ShouldCancelQueuedLeaseWithoutConsumingCapacity(
        CancellationToken cancellationToken
    )
    {
        using var limiter = new AdapterConcurrencyLimiter(1);
        using var firstLease = await limiter.EnterAsync(cancellationToken);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var queuedLeaseTask = limiter.EnterAsync(cts.Token).AsTask();
        cts.Cancel();

        bool canceled = false;
        try
        {
            _ = await queuedLeaseTask.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        await Assert.That(canceled).IsTrue();

        firstLease.Dispose();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));

        using var nextLease = await limiter.EnterAsync(timeout.Token);
    }

    private class FakeAlertStore : IAlertStore
    {
        public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Array.Empty<AlertEvent>());

        public ValueTask<AlertEvent[]> QueryAsync(
            string? stationId,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            int limit,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult(Array.Empty<AlertEvent>());
    }
}
