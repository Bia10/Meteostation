using MeteoStation.Abstractions.Hardware;
using MeteoStation.Abstractions.Status;
using MeteoStation.Abstractions.Storage;
using MeteoStation.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MeteoStation.Host.Tests;

public sealed class SensorHealthCheckTests
{
    [Test]
    public async Task CheckHealthAsync_ShouldBeHealthy_WhenNoSensorStatusRecordsExist(
        CancellationToken cancellationToken
    )
    {
        var healthCheck = new SensorHealthCheck(new FakeStatusStore([]));

        HealthCheckResult result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        await Assert.That(result.Status).IsEqualTo(HealthStatus.Healthy);
    }

    [Test]
    public async Task CheckHealthAsync_ShouldBeDegraded_WhenSensorNeedsAttention(CancellationToken cancellationToken)
    {
        var healthCheck = new SensorHealthCheck(
            new FakeStatusStore([
                new SensorStatus(
                    "station1",
                    "FTA1",
                    Bme680Hardware.PrimaryI2cAddress,
                    DateTimeOffset.UtcNow,
                    null,
                    DateTimeOffset.UtcNow,
                    "Sensor did not respond.",
                    1,
                    SensorState.Missing
                ),
            ])
        );

        HealthCheckResult result = await healthCheck.CheckHealthAsync(new HealthCheckContext(), cancellationToken);

        await Assert.That(result.Status).IsEqualTo(HealthStatus.Degraded);
    }

    private sealed class FakeStatusStore(SensorStatus[] statuses) : IStatusStore
    {
        public ValueTask UpsertAsync(SensorStatus status, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<SensorStatus[]> GetAllAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(statuses);
    }
}
