using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Catalog.Api.HealthChecks;

/// <summary>
/// Startup-перевірка (/health/startup): Каталог стартує повільно (міграції EF Core + сідінг), тому окремий startup-probe
/// не дає оркестратору вбити процес, поки міграції не завершено. Program.cs викликає MarkReady() після DbInitializer.
/// </summary>
public sealed class CatalogStartupHealthCheck : IHealthCheck
{
    private volatile bool _ready;

    public void MarkReady() => _ready = true;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => Task.FromResult(_ready
            ? HealthCheckResult.Healthy("migrations applied, catalog-api started")
            : HealthCheckResult.Unhealthy("catalog-api is applying migrations"));
}
