using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;

namespace MeteoStation.Pipeline;

public sealed class TelemetryPipeline
{
    private readonly IReadingStore _readings;
    private readonly IAlertStore _alerts;
    private readonly IWeatherRule[] _rules;
    private readonly ITelemetryEnricher _enricher;
    private readonly IFallbackReadingStore _fallback;
    private readonly ILogger<TelemetryPipeline> _logger;

    public TelemetryPipeline(
        IReadingStore readings,
        IAlertStore alerts,
        IEnumerable<IWeatherRule> rules,
        ITelemetryEnricher enricher,
        IFallbackReadingStore fallback,
        ILogger<TelemetryPipeline> logger
    )
    {
        _readings = readings;
        _alerts = alerts;
        _rules = rules.ToArray();
        _enricher = enricher;
        _fallback = fallback;
        _logger = logger;
    }

    public async ValueTask ProcessAsync(
        SensorEndpoint endpoint,
        RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        CancellationToken cancellationToken
    )
    {
        double? pressureTrend = null;
        if (raw.HasPressure)
        {
            DateTimeOffset targetTime = raw.ObservedAtUtc.AddHours(-1);
            var closestResult = await _readings.GetClosestPressureReadingAsync(
                endpoint.StationId,
                targetTime,
                TimeSpan.FromMinutes(15),
                cancellationToken
            );
            if (closestResult is not null)
            {
                var (closestPressure, closestObserved) = closestResult.Value;
                double timeDiffHours = (raw.ObservedAtUtc - closestObserved).TotalHours;
                if (timeDiffHours > 0)
                {
                    pressureTrend = (raw.PressureHPa - closestPressure) / timeDiffHours;
                }
            }
        }

        var processed = _enricher.Enrich(endpoint, in raw, sampleIndex, isWarmup, pressureTrend);
        try
        {
            await _readings.AppendAsync(processed, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to write weather reading to Sqlite database for station {StationId}. Appending to JSONL fallback.",
                endpoint.StationId
            );
            try
            {
                await _fallback.AppendAsync(processed, cancellationToken);
            }
            catch (Exception fallbackEx)
            {
                _logger.LogError(
                    fallbackEx,
                    "Failed to write to JSONL fallback for station {StationId}.",
                    endpoint.StationId
                );
            }
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (IWeatherRule rule in _rules)
        {
            RuleResult result = rule.Evaluate(in processed, now);
            if (!result.Triggered)
            {
                continue;
            }

            await _alerts.AppendAsync(
                new AlertEvent(
                    Id: 0,
                    processed.Endpoint.StationId,
                    now,
                    result.Severity,
                    result.RuleName,
                    result.Message,
                    result.Value,
                    result.Threshold
                ),
                cancellationToken
            );

            _logger.LogWarning(
                "Weather rule triggered: {Rule} {StationId} {Message}",
                result.RuleName,
                endpoint.StationId,
                result.Message
            );
        }
    }
}
