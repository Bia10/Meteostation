using System;
using System.Device.I2c;
using Iot.Device.Ft232H;
using Iot.Device.FtCommon;
using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Ft232h;

public sealed class Ft232hAdapter : IAdapterDevice
{
    private static readonly TimeSpan ResetSettleDelay = TimeSpan.FromMilliseconds(50);

    private readonly FtDevice _ftDevice;
    private readonly Lock _stateLock = new();
    private Ft232HDevice? _device;
    private bool _disposed;

    public Ft232hAdapter(FtDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        _ftDevice = device;
        Serial = device.SerialNumber ?? string.Empty;
        Description = device.Description ?? string.Empty;
        _device = new Ft232HDevice(_ftDevice) { I2cBusFrequencyKbps = I2cBusFrequencyKbps };
    }

    public string Serial { get; }
    public string Description { get; }

    public I2cDevice CreateI2cDevice(I2cConnectionSettings settings)
    {
        lock (_stateLock)
        {
            ThrowIfDisposed();
            return GetDeviceOrThrow().CreateI2cDevice(settings);
        }
    }

    public uint I2cBusFrequencyKbps
    {
        get
        {
            lock (_stateLock)
            {
                ThrowIfDisposed();
                return field;
            }
        }
        set
        {
            lock (_stateLock)
            {
                ThrowIfDisposed();
                field = value;
                GetDeviceOrThrow().I2cBusFrequencyKbps = value;
            }
        }
    } = 400;

    public async ValueTask ResetControllerAsync(CancellationToken cancellationToken)
    {
        Ft232HDevice currentDevice;
        uint currentFrequency;
        lock (_stateLock)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();
            currentDevice = GetDeviceOrThrow();
            currentFrequency = currentDevice.I2cBusFrequencyKbps;
            _device = null;
        }

        try
        {
            try
            {
                currentDevice.Reset();
            }
            finally
            {
                currentDevice.Dispose();
            }

            await Task.Delay(ResetSettleDelay, cancellationToken);
        }
        finally
        {
            lock (_stateLock)
            {
                if (!_disposed)
                {
                    _device = new Ft232HDevice(_ftDevice) { I2cBusFrequencyKbps = currentFrequency };
                }
            }
        }
    }

    public void Dispose()
    {
        Ft232HDevice? deviceToDispose;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            deviceToDispose = _device;
            _device = null;
        }

        deviceToDispose?.Dispose();
        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private Ft232HDevice GetDeviceOrThrow() =>
        _device ?? throw new InvalidOperationException("Adapter controller is resetting.");
}
