using System;
using System.Device.I2c;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Iot.Device.Bmxx80;
using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Telemetry;
using UnitsNet;

namespace MeteoStation.Hardware.Sensors;

public sealed class Bme680Sensor : II2cWeatherSensor
{
    private readonly IAdapterDevice _adapter;
    private I2cDevice? _i2c;
    private Bme680? _bme680;

    public Bme680Sensor(IAdapterDevice adapter, SensorEndpoint endpoint)
    {
        _adapter = adapter;
        Endpoint = endpoint;
    }

    public SensorEndpoint Endpoint { get; }

    public ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Open();
        return ValueTask.CompletedTask;
    }

    public ValueTask ReinitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DisposeSensor();
        Open();
        return ValueTask.CompletedTask;
    }

    public ValueTask<ValueResult<RawBme680Reading, SensorReadError>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (_bme680 is null)
            {
                Open();
            }

            long start = Stopwatch.GetTimestamp();
            var reading = _bme680!.Read();
            double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

            ReadingFieldFlags fields = ReadingFieldFlags.None;
            double temperature = 0;
            double humidity = 0;
            double pressure = 0;
            double gas = 0;

            if (reading.Temperature.HasValue)
            {
                fields |= ReadingFieldFlags.Temperature;
                temperature = reading.Temperature.Value.DegreesCelsius;
            }

            if (reading.Humidity.HasValue)
            {
                fields |= ReadingFieldFlags.Humidity;
                humidity = reading.Humidity.Value.Percent;
            }

            if (reading.Pressure.HasValue)
            {
                fields |= ReadingFieldFlags.Pressure;
                pressure = reading.Pressure.Value.Hectopascals;
            }

            if (reading.GasResistance.HasValue)
            {
                fields |= ReadingFieldFlags.GasResistance;
                gas = reading.GasResistance.Value.Ohms;
            }

            var raw = new RawBme680Reading(
                DateTimeOffset.UtcNow,
                temperature,
                humidity,
                pressure,
                gas,
                fields,
                elapsedMs
            );
            return ValueTask.FromResult(ValueResult.Ok<RawBme680Reading, SensorReadError>(raw));
        }
        catch (System.IO.IOException ioEx)
        {
            return ValueTask.FromResult(
                ValueResult.Error<RawBme680Reading, SensorReadError>(
                    new SensorReadError(ioEx.Message, IsTransient: true)
                )
            );
        }
        catch (Exception ex)
        {
            return ValueTask.FromResult(
                ValueResult.Error<RawBme680Reading, SensorReadError>(
                    new SensorReadError(ex.Message, IsTransient: false)
                )
            );
        }
    }

    private void Open()
    {
        DisposeSensor();

        I2cDevice? i2c = null;
        Bme680? bme680 = null;
        try
        {
            i2c = _adapter.CreateI2cDevice(new I2cConnectionSettings(0, Endpoint.I2cAddress));
            bme680 = new Bme680(i2c, Temperature.FromDegreesCelsius(20));
            bme680.Reset();
            Thread.Sleep(20);
            bme680.HeaterIsEnabled = true;
            bme680.GasConversionIsEnabled = true;

            _i2c = i2c;
            _bme680 = bme680;
        }
        catch
        {
            bme680?.Dispose();
            i2c?.Dispose();
            throw;
        }
    }

    private void DisposeSensor()
    {
        _bme680?.Dispose();
        _i2c?.Dispose();
        _bme680 = null;
        _i2c = null;
    }

    public ValueTask DisposeAsync()
    {
        DisposeSensor();
        return ValueTask.CompletedTask;
    }
}
