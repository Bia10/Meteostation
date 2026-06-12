using System;
using System.Device.I2c;
using Iot.Device.Ft232H;
using Iot.Device.FtCommon;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Ft232h;

public sealed class Ft232hAdapter : IAdapterDevice
{
    private readonly Ft232HDevice _device;

    public Ft232hAdapter(FtDevice device)
    {
        Serial = device.SerialNumber ?? string.Empty;
        Description = device.Description ?? string.Empty;
        _device = new Ft232HDevice(device);
    }

    public string Serial { get; }
    public string Description { get; }

    public I2cDevice CreateI2cDevice(I2cConnectionSettings settings)
    {
        return _device.CreateI2cDevice(settings);
    }

    public uint I2cBusFrequencyKbps
    {
        get => _device.I2cBusFrequencyKbps;
        set => _device.I2cBusFrequencyKbps = value;
    }

    public void Dispose() => _device.Dispose();
}
