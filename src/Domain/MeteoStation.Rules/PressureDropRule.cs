using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Rules;

public sealed class PressureDropRule : IWeatherRule
{
    private readonly RuleOptions _options;

    public PressureDropRule(IOptions<RuleOptions> options) => _options = options.Value;

    public string Name => nameof(PressureDropRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        if (reading.PressureTrendHPa1h is null || reading.PressureTrendHPa1h > _options.PressureDropHPaPerHour)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "Pressure dropping quickly",
            reading.PressureTrendHPa1h,
            _options.PressureDropHPaPerHour
        );
    }
}
