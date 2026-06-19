using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;

namespace MeteoStation.Rules;

public sealed class PressureDropRule(IMeteoStationSettings settings) : IWeatherRule
{
    public string Name => nameof(PressureDropRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        var rules = settings.Current.Rules;
        if (reading.PressureTrendHPa1h is null || reading.PressureTrendHPa1h > rules.PressureDropHPaPerHour)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "Pressure dropping quickly",
            reading.PressureTrendHPa1h,
            rules.PressureDropHPaPerHour
        );
    }
}
