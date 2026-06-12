namespace MeteoStation.Abstractions.Rules;

public readonly record struct RuleResult(
    bool Triggered,
    AlertSeverity Severity,
    string RuleName,
    string Message,
    double? Value,
    double? Threshold
)
{
    public static RuleResult None(string ruleName) =>
        new(false, AlertSeverity.Info, ruleName, string.Empty, null, null);
}
