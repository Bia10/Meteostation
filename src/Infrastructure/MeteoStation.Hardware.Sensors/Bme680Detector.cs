using System;
using System.Device.I2c;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Sensors;

public static class Bme680Detector
{
    public static bool TryDetect(IAdapterDevice adapter, byte address)
    {
        try
        {
            using I2cDevice device = adapter.CreateI2cDevice(new I2cConnectionSettings(0, address));
            return TryReadChipId(device, out byte chipId) && chipId == 0x61;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryReadChipId(I2cDevice device, out byte chipId)
    {
        chipId = 0x00;

        ReadOnlySpan<byte> register = [0xD0];
        Span<byte> response = stackalloc byte[1];

        device.WriteRead(register, response);
        chipId = response[0];
        return true;
    }
}
