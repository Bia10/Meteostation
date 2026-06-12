using System;
using System.Collections.Generic;
using Iot.Device.FtCommon;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Ft232h;

public sealed class Ft232hHardwareProvider : IAdapterHardwareProvider
{
    public IReadOnlyList<AdapterIdentity> GetConnectedAdapters()
    {
        var devices = FtCommon.GetDevices();
        var result = new List<AdapterIdentity>(devices.Count);
        for (int i = 0; i < devices.Count; i++)
        {
            var d = devices[i];
            result.Add(
                new AdapterIdentity(
                    d.SerialNumber ?? string.Empty,
                    d.Description ?? string.Empty,
                    d.Description ?? $"FT232H-{i}"
                )
            );
        }
        return result;
    }

    public IAdapterDevice OpenAdapter(string serial)
    {
        var devices = FtCommon.GetDevices();
        for (int i = 0; i < devices.Count; i++)
        {
            var d = devices[i];
            if (string.Equals(d.SerialNumber, serial, StringComparison.OrdinalIgnoreCase))
            {
                return new Ft232hAdapter(d);
            }
        }
        throw new InvalidOperationException($"FT232H adapter with serial '{serial}' was not found.");
    }
}
