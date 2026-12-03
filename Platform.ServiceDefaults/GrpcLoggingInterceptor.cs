using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Серверний interceptor: структуровано логує метод, peer, статус і тривалість кожного gRPC-виклику;
/// помилки — зі статусом RpcException; неочікувані винятки перетворюються на Internal без деталей.
/// </summary>
public sealed class GrpcLoggingInterceptor(ILogger<GrpcLoggingInterceptor> logger) : Interceptor
{
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var response = await continuation(request, context);
            logger.LogInformation("gRPC {GrpcMethod} from {Peer} completed with {GrpcStatus} in {ElapsedMs:0.0} ms",
                context.Method, context.Peer, StatusCode.OK, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return response;
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "gRPC {GrpcMethod} from {Peer} failed with {GrpcStatus} in {ElapsedMs:0.0} ms: {Detail}",
                context.Method, context.Peer, ex.StatusCode, Stopwatch.GetElapsedTime(started).TotalMilliseconds, ex.Status.Detail);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "gRPC {GrpcMethod} from {Peer} failed with {GrpcStatus} in {ElapsedMs:0.0} ms",
                context.Method, context.Peer, StatusCode.Internal, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw new RpcException(new Status(StatusCode.Internal, "Internal server error"));
        }
    }
}

/// <summary>
/// Клієнтський interceptor: додає X-Correlation-Id поточного запиту в метадані КОЖНОГО вихідного gRPC-виклику
/// (дублює CorrelationIdDelegatingHandler на рівні gRPC Metadata, щоб заголовок був і без HttpClient-конвеєра).
/// </summary>
public sealed class CorrelationIdClientInterceptor(Microsoft.AspNetCore.Http.IHttpContextAccessor accessor) : Interceptor
{
    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request, ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        var correlationId = accessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string
                            ?? Activity.Current?.TraceId.ToString();
        var headers = context.Options.Headers ?? new Metadata();
        if (correlationId is not null && headers.Get(CorrelationIdMiddleware.HeaderName.ToLowerInvariant()) is null)
            headers.Add(CorrelationIdMiddleware.HeaderName.ToLowerInvariant(), correlationId);

        var options = context.Options.WithHeaders(headers);
        return continuation(request, new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options));
    }
}

public static class GrpcExtensions
{
    /// <summary>AddGrpc з логуючим interceptor-ом і детальними помилками лише в Development.</summary>
    public static IServiceCollection AddPlatformGrpc(this IServiceCollection services, bool isDevelopment)
    {
        services.AddGrpc(o =>
        {
            o.Interceptors.Add<GrpcLoggingInterceptor>();
            o.EnableDetailedErrors = isDevelopment;
        });
        return services;
    }
}
