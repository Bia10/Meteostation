using System;
using System.Collections.Generic;
using System.Device.I2c;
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

        public I2cDevice CreateI2cDevice(I2cConnectionSettings settings)
        {
            return new FakeI2cDevice();
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private class FakeSensor : II2cWeatherSensor
    {
        public SensorEndpoint Endpoint { get; set; }
        public bool Initialized { get; private set; }
        public int ReadCount { get; private set; }

        public ValueTask InitializeAsync(CancellationToken cancellationToken)
        {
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

        public ValueTask ReinitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private class FakeSensorFactory : IWeatherSensorFactory
    {
        public FakeSensor Sensor { get; } = new FakeSensor();

        public bool TryDetect(IAdapterDevice adapter, byte address) => true;

        public II2cWeatherSensor CreateSensor(IAdapterDevice adapter, SensorEndpoint endpoint)
        {
            Sensor.Endpoint = endpoint;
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
        public List<ProcessedWeatherReading> Readings { get; } = new();

        public ValueTask InitializeAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask AppendAsync(ProcessedWeatherReading reading, CancellationToken cancellationToken)
        {
            Readings.Add(reading);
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

    [Test]
    public async Task AdapterWorker_ShouldInitializeAndPollSensors()
    {
        // Arrange
        var options = new AdapterOptions
        {
            Serial = "123456",
            Name = "MockAdapter",
            PeriodMs = 10,
            Sensors = new[]
            {
                new SensorOptions
                {
                    StationId = "station1",
                    Address = "0x76",
                    Location = "test",
                },
            },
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

        var pipeline = new TelemetryPipeline(
            readingStore,
            new FakeAlertStore(),
            Array.Empty<IWeatherRule>(),
            new TelemetryEnricher(new TelemetryValidator()),
            new FakeFallbackWriter(),
            NullLogger<TelemetryPipeline>.Instance
        );

        var worker = new AdapterWorker(
            options,
            acquisition,
            device,
            pipeline,
            new AdapterConcurrencyLimiter(1),
            statusStore,
            sensorFactory,
            NullLogger<AdapterWorker>.Instance
        );

        // Act & Assert
        // We run the worker in a task and cancel it after a brief delay
        using var cts = new CancellationTokenSource();
        var runTask = worker.RunAsync(cts.Token);

        await Task.Delay(50);
        cts.Cancel();

        try
        {
            await runTask;
        }
        catch (OperationCanceledException) { }

        // Assert
        await Assert.That(sensorFactory.Sensor.Initialized).IsTrue();
        await Assert.That(sensorFactory.Sensor.ReadCount).IsGreaterThan(0);
        await Assert.That(readingStore.Readings.Count).IsGreaterThan(0);
        await Assert.That(readingStore.Readings[0].Endpoint.StationId).IsEqualTo("station1");
    }

    private class FakeAlertStore : IAlertStore
    {
        public ValueTask AppendAsync(AlertEvent alert, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AlertEvent[]> GetRecentAsync(int limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Array.Empty<AlertEvent>());
    }
}
