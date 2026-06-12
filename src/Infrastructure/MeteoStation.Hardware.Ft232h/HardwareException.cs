namespace MeteoStation.Hardware.Ft232h;

public sealed class HardwareException : Exception
{
    public HardwareException(string message)
        : base(message) { }

    public HardwareException(string message, Exception innerException)
        : base(message, innerException) { }
}
