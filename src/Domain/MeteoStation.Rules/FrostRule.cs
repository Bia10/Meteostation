using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;

namespace MeteoStation.Rules;

public sealed class FrostRule(IMeteoStationSettings settings) : IWeatherRule
{
    public string Name => nameof(FrostRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        var rules = settings.Current.Rules;
        if (!reading.HasTemperature || reading.TemperatureC > rules.FrostWarningC)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "Frost risk",
            reading.TemperatureC,
            rules.FrostWarningC
        );
    }
}
