using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MeteoStation.Host.Tests;

public sealed class MeteoHealthCheckEndpointsTests
{
    [Test]
    public async Task CreateLivenessOptions_ShouldExcludeDependencyChecks(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        HealthCheckOptions options = MeteoHealthCheckEndpoints.CreateLivenessOptions();
        var registration = CreateRegistration("ready");

        await Assert.That(options.AllowCachingResponses).IsFalse();
        await Assert.That(options.Predicate).IsNotNull();
        await Assert.That(options.Predicate!(registration)).IsFalse();
    }

    [Test]
    public async Task CreateReadinessOptions_ShouldFilterReadyChecksAndReturnServiceUnavailableForDegradedStatus(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        HealthCheckOptions options = MeteoHealthCheckEndpoints.CreateReadinessOptions();
        var readyRegistration = CreateRegistration("ready");
        var unrelatedRegistration = CreateRegistration("live");

        await Assert.That(options.AllowCachingResponses).IsFalse();
        await Assert.That(options.Predicate).IsNotNull();
        await Assert.That(options.Predicate!(readyRegistration)).IsTrue();
        await Assert.That(options.Predicate!(unrelatedRegistration)).IsFalse();
        await Assert
            .That(options.ResultStatusCodes[HealthStatus.Degraded])
            .IsEqualTo(StatusCodes.Status503ServiceUnavailable);
        await Assert
            .That(options.ResultStatusCodes[HealthStatus.Unhealthy])
            .IsEqualTo(StatusCodes.Status503ServiceUnavailable);
    }

    private static HealthCheckRegistration CreateRegistration(params string[] tags) =>
        new("test", static _ => new NoOpHealthCheck(), failureStatus: null, tags, timeout: default);

    private sealed class NoOpHealthCheck : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(HealthCheckResult.Healthy());
    }
}
