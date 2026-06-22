using System;
using System.Device.I2c;

namespace MeteoStation.Abstractions.Hardware;

public interface IAdapterDevice : IDisposable
{
    string Serial { get; }
    string Description { get; }
    I2cDevice CreateI2cDevice(I2cConnectionSettings settings);
    uint I2cBusFrequencyKbps { get; set; }
    ValueTask ResetControllerAsync(CancellationToken cancellationToken);
}
