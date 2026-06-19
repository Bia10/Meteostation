using System;
using System.Device.I2c;
using Iot.Device.Ft232H;
using Iot.Device.FtCommon;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Ft232h;

public sealed class Ft232hAdapter : IAdapterDevice
{
    private readonly FtDevice _ftDevice;
    private Ft232HDevice _device;
    private uint _i2cBusFrequencyKbps = 400;

    public Ft232hAdapter(FtDevice device)
    {
        _ftDevice = device;
        Serial = device.SerialNumber ?? string.Empty;
        Description = device.Description ?? string.Empty;
        _device = new Ft232HDevice(_ftDevice);
    }

    public string Serial { get; }
    public string Description { get; }

    public I2cDevice CreateI2cDevice(I2cConnectionSettings settings)
    {
        return _device.CreateI2cDevice(settings);
    }

    public uint I2cBusFrequencyKbps
    {
        get => _i2cBusFrequencyKbps;
        set
        {
            _i2cBusFrequencyKbps = value;
            _device.I2cBusFrequencyKbps = value;
        }
    }

    public void ResetController()
    {
        _device.Reset();
        _device.Dispose();
        Thread.Sleep(50);
        _device = new Ft232HDevice(_ftDevice);
        _device.I2cBusFrequencyKbps = _i2cBusFrequencyKbps;
    }

    public void Dispose() => _device.Dispose();
}
