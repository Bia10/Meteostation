using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;

namespace MeteoStation.Rules;

public sealed class HighHumidityRule(IMeteoStationSettings settings) : IWeatherRule
{
    public string Name => nameof(HighHumidityRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        var rules = settings.Current.Rules;
        if (!reading.HasHumidity || reading.HumidityPercent < rules.HighHumidityPercent)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "High humidity",
            reading.HumidityPercent,
            rules.HighHumidityPercent
        );
    }
}
