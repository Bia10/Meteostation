using Iot.Device.FtCommon;

namespace MeteoStation.Hardware.Ft232h;

public sealed class Ft232hEnumerator
{
    public Ft232hAdapterDescriptor[] Enumerate()
    {
        var devices = FtCommon.GetDevices();
        var result = new Ft232hAdapterDescriptor[devices.Count];

        for (int i = 0; i < devices.Count; i++)
        {
            var d = devices[i];
            result[i] = new Ft232hAdapterDescriptor(
                d.SerialNumber ?? string.Empty,
                d.Description ?? string.Empty,
                d.Type.ToString() ?? string.Empty,
                d.Description ?? $"FT232H-{i}"
            );
        }

        return result;
    }
}
