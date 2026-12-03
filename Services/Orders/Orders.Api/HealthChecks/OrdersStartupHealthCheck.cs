using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Orders.Api.HealthChecks;

/// <summary>
/// Startup-перевірка (/health/startup): Healthy, коли застосунок повністю запустився (IHostApplicationLifetime.ApplicationStarted).
/// Легка, без звернень до БД — стан бази перевіряє "orders-db" (AddSqlServer, тег ready) у Program.cs.
/// </summary>
public sealed class OrdersStartupHealthCheck(IHostApplicationLifetime lifetime) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => Task.FromResult(lifetime.ApplicationStarted.IsCancellationRequested
            ? HealthCheckResult.Healthy("orders-api started")
            : HealthCheckResult.Unhealthy("orders-api is still starting"));
}
