using System;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MeteoStation.Host;

internal static class MeteoHealthCheckEndpoints
{
    private const string ReadyTag = "ready";

    public static HealthCheckOptions CreateLivenessOptions() =>
        new() { AllowCachingResponses = false, Predicate = static _ => false };

    public static HealthCheckOptions CreateReadinessOptions() =>
        new()
        {
            AllowCachingResponses = false,
            Predicate = static registration => HasTag(registration, ReadyTag),
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        };

    private static bool HasTag(HealthCheckRegistration registration, string expectedTag)
    {
        foreach (string candidateTag in registration.Tags)
        {
            if (string.Equals(candidateTag, expectedTag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
