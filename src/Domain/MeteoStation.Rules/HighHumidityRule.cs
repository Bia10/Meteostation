using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Rules;

public sealed class HighHumidityRule : IWeatherRule
{
    private readonly RuleOptions _options;

    public HighHumidityRule(IOptions<RuleOptions> options) => _options = options.Value;

    public string Name => nameof(HighHumidityRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        if (!reading.HasHumidity || reading.HumidityPercent < _options.HighHumidityPercent)
        {
            return RuleResult.None(Name);
        }

        return new RuleResult(
            true,
            AlertSeverity.Warning,
            Name,
            "High humidity",
            reading.HumidityPercent,
            _options.HighHumidityPercent
        );
    }
}
