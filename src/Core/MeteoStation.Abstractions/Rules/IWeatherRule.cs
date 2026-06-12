using MeteoStation.Abstractions.Telemetry;

namespace MeteoStation.Abstractions.Rules;

public interface IWeatherRule
{
    string Name { get; }

    RuleResult Evaluate(in ProcessedWeatherReading reading, DateTimeOffset nowUtc);
}
