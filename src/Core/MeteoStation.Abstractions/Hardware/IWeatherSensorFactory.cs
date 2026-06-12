namespace MeteoStation.Abstractions.Hardware;

public interface IWeatherSensorFactory
{
    bool TryDetect(IAdapterDevice adapter, byte address);
    II2cWeatherSensor CreateSensor(IAdapterDevice adapter, SensorEndpoint endpoint);
}
