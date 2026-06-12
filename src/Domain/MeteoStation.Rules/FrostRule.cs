using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Rules;

public sealed class FrostRule : IWeatherRule
{
    private readonly RuleOptions _options;

    public FrostRule(IOptions<RuleOptions> options) => _options = options.Value;

    public string Name => nameof(FrostRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        if (!reading.HasTemperature || reading.TemperatureC > _options.FrostWarningC)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "Frost risk",
            reading.TemperatureC,
            _options.FrostWarningC
        );
    }
}
