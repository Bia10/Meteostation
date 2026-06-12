using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Rules;

public sealed class SensorWarmupRule : IWeatherRule
{
    public string Name => nameof(SensorWarmupRule);

    public RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc)
    {
        return reading.IsWarmup
            ? new RuleResult(true, AlertSeverity.Info, Name, "Gas sensor warming up", null, null)
            : RuleResult.None(Name);
    }
}
