using Grpc.Core;
using Grpc.Health.V1;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Platform.Aggregator.HealthChecks;

/// <summary>
/// Перевірка gRPC-залежності Aggregator через стандартний gRPC Health Checking Protocol
/// (grpc.health.v1.Health/Check; у сервісі — AddGrpcHealthChecks + MapGrpcHealthChecksService).
/// Короткий дедлайн 2 с; RpcException → Unhealthy (статус збою задає реєстрація: для Reviews — Degraded), збій логується.
/// Ідемпотентна, без побічних ефектів у сервісі.
/// </summary>
public sealed class GrpcDependencyHealthCheck(
    GrpcClientFactory clientFactory,
    ILogger<GrpcDependencyHealthCheck> logger,
    string serviceName) : IHealthCheck
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        // Іменований клієнт Health.HealthClient ("<service>-health") зареєстровано в Program.cs.
        var client = clientFactory.CreateClient<Health.HealthClient>($"{serviceName}-health");
        try
        {
            var reply = await client.CheckAsync(new HealthCheckRequest(),
                deadline: DateTime.UtcNow.Add(Deadline), cancellationToken: ct);

            return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving
                ? HealthCheckResult.Healthy($"{serviceName} is serving")
                : new HealthCheckResult(context.Registration.FailureStatus, $"{serviceName} status: {reply.Status}");
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "{Service} gRPC health check failed with {GrpcStatus}", serviceName, ex.StatusCode);
            return new HealthCheckResult(context.Registration.FailureStatus, $"{serviceName} is unavailable ({ex.StatusCode})", ex);
        }
    }
}
