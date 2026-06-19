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

    public async ValueTask InitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await OpenAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask ReinitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DisposeSensor();
        await OpenAsync(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<ValueResult<RawBme680Reading, SensorReadError>> ReadAsync(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            await EnsureOpenAsync(cancellationToken).ConfigureAwait(false);
            long start = Stopwatch.GetTimestamp();
            var reading = _bme680!.Read();
            double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            return ValueResult.Ok<RawBme680Reading, SensorReadError>(
                new RawBme680Reading(
                    DateTimeOffset.UtcNow,
                    GetTemperatureC(reading.Temperature, out var fields),
                    GetHumidityPercent(reading.Humidity, ref fields),
                    GetPressureHPa(reading.Pressure, ref fields),
                    GetGasOhms(reading.GasResistance, ref fields),
                    fields,
                    elapsedMs
                )
            );
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (System.IO.IOException ioEx)
        {
            return ValueResult.Error<RawBme680Reading, SensorReadError>(
                new SensorReadError(ioEx.Message, IsTransient: true)
            );
        }
        catch (Exception ex)
        {
            return ValueResult.Error<RawBme680Reading, SensorReadError>(
                new SensorReadError(ex.Message, IsTransient: false)
            );
        }
    }

    private async ValueTask EnsureOpenAsync(CancellationToken cancellationToken)
    {
        if (_bme680 is null)
        {
            await OpenAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static double GetTemperatureC(Temperature? temperature, out ReadingFieldFlags fields)
    {
        fields = ReadingFieldFlags.None;
        if (!temperature.HasValue)
        {
            return 0;
        }

        fields |= ReadingFieldFlags.Temperature;
        return temperature.Value.DegreesCelsius;
    }

    private static double GetHumidityPercent(RelativeHumidity? humidity, ref ReadingFieldFlags fields)
    {
        if (!humidity.HasValue)
        {
            return 0;
        }

        fields |= ReadingFieldFlags.Humidity;
        return humidity.Value.Percent;
    }

    private static double GetPressureHPa(Pressure? pressure, ref ReadingFieldFlags fields)
    {
        if (!pressure.HasValue)
        {
            return 0;
        }

        fields |= ReadingFieldFlags.Pressure;
        return pressure.Value.Hectopascals;
    }

    private static double GetGasOhms(ElectricResistance? gasResistance, ref ReadingFieldFlags fields)
    {
        if (!gasResistance.HasValue)
        {
            return 0;
        }

        fields |= ReadingFieldFlags.GasResistance;
        return gasResistance.Value.Ohms;
    }

    private async ValueTask OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        DisposeSensor();

        I2cDevice? i2c = null;
        Bme680? bme680 = null;
        try
        {
            i2c = _adapter.CreateI2cDevice(new I2cConnectionSettings(0, Endpoint.I2cAddress));
            bme680 = new Bme680(i2c, Temperature.FromDegreesCelsius(20));
            bme680.Reset();
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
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
