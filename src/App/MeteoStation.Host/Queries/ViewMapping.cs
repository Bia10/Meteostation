using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;

namespace MeteoStation.Host.Queries;

public static class ViewMapping
{
    public static StationLatestView ToView(in ProcessedWeatherReading reading) =>
        new(
            reading.Endpoint.StationId,
            reading.Endpoint.Location,
            reading.Endpoint.AdapterSerial,
            reading.Endpoint.I2cAddress,
            reading.ObservedAtUtc,
            reading.TemperatureC,
            reading.HumidityPercent,
            reading.PressureHPa,
            reading.GasResistanceOhms,
            reading.DewPointC,
            reading.AbsoluteHumidityGM3,
            reading.GasScorePercent,
            reading.Fields,
            reading.Quality,
            reading.IsWarmup
        );

    public static AlertView ToView(in AlertEvent alert) =>
        new(alert.Id, alert.StationId, alert.ObservedAtUtc, alert.Severity, alert.RuleName, alert.Message);
}
