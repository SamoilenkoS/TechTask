using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace TechTask.Infrastructure.HealthChecks;

public sealed class RedisHealthCheck(IConnectionMultiplexer multiplexer) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(multiplexer.IsConnected
            ? HealthCheckResult.Healthy("Redis connected")
            : HealthCheckResult.Unhealthy("Redis multiplexer is not connected"));
    }
}
