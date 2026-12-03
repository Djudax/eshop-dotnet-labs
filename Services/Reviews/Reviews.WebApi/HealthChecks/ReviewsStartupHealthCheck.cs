using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Reviews.WebApi.HealthChecks;

/// <summary>Startup-перевірка (/health/startup): Healthy після повного старту (індекси/сідінг MongoInitializer — hosted service).</summary>
public sealed class ReviewsStartupHealthCheck(IHostApplicationLifetime lifetime) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => Task.FromResult(lifetime.ApplicationStarted.IsCancellationRequested
            ? HealthCheckResult.Healthy("reviews-api started")
            : HealthCheckResult.Unhealthy("reviews-api is still starting"));
}
