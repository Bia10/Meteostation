using MeteoStation.Abstractions.Hardware;

namespace MeteoStation.Hardware.Sensors;

public sealed class WeatherSensorFactory : IWeatherSensorFactory
{
    public bool TryDetect(IAdapterDevice adapter, byte address)
    {
        return Bme680Detector.TryDetect(adapter, address);
    }

    public II2cWeatherSensor CreateSensor(IAdapterDevice adapter, SensorEndpoint endpoint)
    {
        return new Bme680Sensor(adapter, endpoint);
    }
}
