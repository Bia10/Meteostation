using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Rules;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Abstractions.Telemetry;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace MeteoStation.Pipeline;

public sealed class TelemetryPipeline(
    IReadingStore readings,
    IAlertStore alerts,
    IEnumerable<IWeatherRule> rules,
    ITelemetryEnricher enricher,
    IFallbackReadingStore fallback,
    WeatherReadingEventBus readingEvents,
    ILogger<TelemetryPipeline> logger
) : ITelemetryPipeline
{
    private const byte ActiveAlertMarker = 1;

    private readonly IReadingStore _readings = readings;
    private readonly IAlertStore _alerts = alerts;
    private readonly IWeatherRule[] _rules = [.. rules];
    private readonly ITelemetryEnricher _enricher = enricher;
    private readonly IFallbackReadingStore _fallback = fallback;
    private readonly WeatherReadingEventBus _readingEvents = readingEvents;
    private readonly ILogger<TelemetryPipeline> _logger = logger;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<
        (string StationId, string RuleName),
        byte
    > _activeAlerts = new();

    public async ValueTask ProcessAsync(
        SensorEndpoint endpoint,
        RawBme680Reading raw,
        long sampleIndex,
        bool isWarmup,
        CancellationToken cancellationToken
    )
    {
        double? pressureTrend = await CalculatePressureTrendAsync(endpoint, raw, cancellationToken);
        var processed = _enricher.Enrich(endpoint, in raw, sampleIndex, isWarmup, pressureTrend);
        if (!await TryAppendReadingAsync(endpoint.StationId, processed, cancellationToken))
        {
            return;
        }

        _readingEvents.Publish(in processed);
        await ApplyRulesAsync(endpoint.StationId, processed, cancellationToken);
    }

    private async ValueTask<double?> CalculatePressureTrendAsync(
        SensorEndpoint endpoint,
        RawBme680Reading raw,
        CancellationToken cancellationToken
    )
    {
        if (!raw.HasPressure)
        {
            return null;
        }

        DateTimeOffset targetTime = raw.ObservedAtUtc.AddHours(-1);
        var closestResult = await _readings.GetClosestPressureReadingAsync(
            endpoint.StationId,
            targetTime,
            TimeSpan.FromMinutes(15),
            cancellationToken
        );
        if (closestResult is null)
        {
            return null;
        }

        var (closestPressure, closestObserved) = closestResult.Value;
        double timeDiffHours = (raw.ObservedAtUtc - closestObserved).TotalHours;
        return timeDiffHours > 0 ? (raw.PressureHPa - closestPressure) / timeDiffHours : null;
    }

    private async ValueTask<bool> TryAppendReadingAsync(
        string stationId,
        ProcessedWeatherReading processed,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _readings.AppendAsync(processed, cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            await AppendFallbackReadingAsync(stationId, processed, ex, cancellationToken);
        }

        return false;
    }

    private async ValueTask AppendFallbackReadingAsync(
        string stationId,
        ProcessedWeatherReading processed,
        Exception durableStoreException,
        CancellationToken cancellationToken
    )
    {
        _logger.ZLogError(
            durableStoreException,
            $"Failed to write weather reading to Sqlite database for station {stationId}. Appending to JSONL fallback."
        );

        try
        {
            await _fallback.AppendAsync(processed, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception fallbackEx)
        {
            _logger.ZLogError(fallbackEx, $"Failed to write to JSONL fallback for station {stationId}.");
        }
    }

    private async ValueTask ApplyRulesAsync(
        string stationId,
        ProcessedWeatherReading processed,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (IWeatherRule rule in _rules)
        {
            RuleResult result = rule.Evaluate(in processed, now);
            var key = (stationId, rule.Name);

            if (result.Triggered)
            {
                if (!_activeAlerts.TryAdd(key, ActiveAlertMarker))
                {
                    continue;
                }

                try
                {
                    await RecordTriggeredAlertAsync(stationId, result, now, cancellationToken);
                }
                catch
                {
                    _activeAlerts.TryRemove(key, out _);
                    throw;
                }

                continue;
            }

            if (_activeAlerts.TryRemove(key, out _))
            {
                _logger.ZLogInformation($"Weather rule cleared: {rule.Name} {stationId}");
            }
        }
    }

    private async ValueTask RecordTriggeredAlertAsync(
        string stationId,
        RuleResult result,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken
    )
    {
        await _alerts.AppendAsync(
            new AlertEvent(
                Id: 0,
                stationId,
                observedAtUtc,
                result.Severity,
                result.RuleName,
                result.Message,
                result.Value,
                result.Threshold
            ),
            cancellationToken
        );

        LogTriggeredRule(stationId, result);
    }

    private void LogTriggeredRule(string stationId, RuleResult result)
    {
        switch (result.Severity)
        {
            case AlertSeverity.Critical:
                _logger.ZLogError($"Weather rule triggered: {result.RuleName} {stationId} {result.Message}");
                break;
            case AlertSeverity.Warning:
                _logger.ZLogWarning($"Weather rule triggered: {result.RuleName} {stationId} {result.Message}");
                break;
            default:
                _logger.ZLogInformation($"Weather rule triggered: {result.RuleName} {stationId} {result.Message}");
                break;
        }
    }
}
