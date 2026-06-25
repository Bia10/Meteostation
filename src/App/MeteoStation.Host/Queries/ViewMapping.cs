using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Host.UiModels;
using MeteoStation.Meteorology;

namespace MeteoStation.Host.Queries;

public static class ViewMapping
{
    public static StationLatestView ToView(in ProcessedWeatherReading reading) =>
        new(
            reading.Endpoint.StationId,
            reading.Endpoint.Location,
            reading.Endpoint.ElevationM,
            reading.Endpoint.AdapterSerial,
            reading.Endpoint.AdapterName,
            reading.Endpoint.I2cAddress,
            reading.ObservedAtUtc,
            reading.TemperatureC,
            reading.HumidityPercent,
            reading.PressureHPa,
            reading.GasResistanceOhms,
            reading.DewPointC,
            reading.AbsoluteHumidityGM3,
            reading.GasScorePercent,
            reading.PressureTrendHPa1h,
            reading.CalculateMeteorology(),
            reading.Fields,
            reading.Quality,
            reading.IsWarmup,
            null,
            null,
            null,
            null,
            0
        );

    public static AlertView ToView(in AlertEvent alert) =>
        ToView(in alert, StationDisplayLookup.Resolve(alert.StationId).StationName);

    public static AlertView ToView(in AlertEvent alert, string displayName) =>
        new(alert.Id, alert.StationId, displayName, alert.ObservedAtUtc, alert.Severity, alert.RuleName, alert.Message);
}
