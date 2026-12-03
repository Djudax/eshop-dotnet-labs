using Catalog.Grpc;
using Grpc.Core;
using Grpc.Health.V1;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Http.Resilience;
using Orders.Grpc;
using Platform.Aggregator;
using Platform.Aggregator.HealthChecks;
using Polly;
using Reviews.Grpc;

var builder = WebApplication.CreateBuilder(args);

// ServiceDefaults: service discovery, Standard Resilience Handler для ВСІХ клієнтів (ConfigureHttpClientDefaults),
// CorrelationId-handler, OpenTelemetry (+ Meter "Polly").
builder.AddServiceDefaults();

// =====================================================================================================
// Resilience gRPC-клієнтів (Лаб. 07). Обґрунтування параметрів — README.md, розділ «Лаб. 07».
//
// Два рівні:
//  1) HTTP-рівень (Polly, Microsoft.Extensions.Http.Resilience): мережеві збої, таймаути, circuit breaker.
//     Стандартний обробник з ServiceDefaults спершу ПРИБИРАЄМО (RemoveAllResilienceHandlers), потім додаємо
//     власний — обробники не нашаровуються. gRPC завжди ходить POST-ом, але всі три методи (GetOrder,
//     GetProductsByIds, GetProductReviews) — ідемпотентні читання, тож повтори для них безпечні
//     (DisableForUnsafeHttpMethods лишається в дефолтах ServiceDefaults для звичайних HttpClient).
//  2) gRPC-рівень (ServiceConfig.RetryPolicy): gRPC повертає Unavailable / ResourceExhausted у трейлерах з HTTP 200,
//     тому HTTP-обробник їх не бачить — повтори за gRPC-статусами робить вбудована retry-політика клієнта.
// =====================================================================================================

// gRPC retry-політика за статусами; maxAttempts включає першу спробу.
static ServiceConfig GrpcRetry(int maxAttempts) => new()
{
    MethodConfigs =
    {
        new MethodConfig
        {
            Names = { MethodName.Default },
            RetryPolicy = new RetryPolicy
            {
                MaxAttempts = maxAttempts,
                InitialBackoff = TimeSpan.FromSeconds(0.5),
                MaxBackoff = TimeSpan.FromSeconds(4),
                BackoffMultiplier = 2,
                RetryableStatusCodes = { StatusCode.Unavailable, StatusCode.ResourceExhausted }
            }
        }
    }
};

// Логування переходів circuit breaker: Open — Error, Half-Open — Warning, Closed — Information.
static void LogCircuit(HttpStandardResilienceOptions o, IServiceProvider sp, string client)
{
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Platform.Aggregator.Resilience");
    o.CircuitBreaker.OnOpened = args =>
    {
        logger.LogError("Circuit for {Client} opened for {Duration} ({Outcome})", client, args.BreakDuration,
            args.Outcome.Exception?.Message ?? args.Outcome.Result?.StatusCode.ToString());
        return ValueTask.CompletedTask;
    };
    o.CircuitBreaker.OnHalfOpened = _ =>
    {
        logger.LogWarning("Circuit for {Client} half-opened: probing", client);
        return ValueTask.CompletedTask;
    };
    o.CircuitBreaker.OnClosed = _ =>
    {
        logger.LogInformation("Circuit for {Client} closed", client);
        return ValueTask.CompletedTask;
    };
    o.Retry.OnRetry = args =>
    {
        logger.LogWarning("Retry {Attempt} for {Client} after {Delay} ({Outcome})", args.AttemptNumber + 1, client,
            args.RetryDelay, args.Outcome.Exception?.Message ?? args.Outcome.Result?.StatusCode.ToString());
        return ValueTask.CompletedTask;
    };
}

// ---- Orders — КРИТИЧНИЙ (без замовлення картки немає): більше повторів, чутливий breaker. ----
builder.Services.AddGrpcClient<OrdersGrpc.OrdersGrpcClient>(o => o.Address = new Uri("https+http://orders-api"))
    .ConfigureChannel(channel => channel.ServiceConfig = GrpcRetry(maxAttempts: 4))
    .AddInterceptor<CorrelationIdClientInterceptor>()
    .RemoveAllResilienceHandlers()
    .AddStandardResilienceHandler()
    .Configure((o, sp) =>
    {
        o.Retry.MaxRetryAttempts = 3;
        o.Retry.Delay = TimeSpan.FromMilliseconds(300);
        o.Retry.BackoffType = DelayBackoffType.Exponential;
        o.Retry.UseJitter = true;
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);   // ≈ 2 с × 4 спроби + затримки
        o.CircuitBreaker.FailureRatio = 0.3;
        o.CircuitBreaker.MinimumThroughput = 10;                    // навчальний стенд: мало запитів
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30); // ≥ 2 × AttemptTimeout
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
        LogCircuit(o, sp, "orders-api");
    });

// ---- Catalog — КРИТИЧНИЙ (без товарів картку не зібрати): найбільше повторів, найчутливіший breaker. ----
builder.Services.AddGrpcClient<CatalogGrpc.CatalogGrpcClient>(o => o.Address = new Uri("https+http://catalog-api"))
    .ConfigureChannel(channel => channel.ServiceConfig = GrpcRetry(maxAttempts: 4))
    .AddInterceptor<CorrelationIdClientInterceptor>()
    .RemoveAllResilienceHandlers()
    .AddStandardResilienceHandler()
    .Configure((o, sp) =>
    {
        o.Retry.MaxRetryAttempts = 5;
        o.Retry.Delay = TimeSpan.FromMilliseconds(200);
        o.Retry.BackoffType = DelayBackoffType.Exponential;
        o.Retry.UseJitter = true;
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(12);   // ≈ 2 с × 6 спроб з урахуванням затримок
        o.CircuitBreaker.FailureRatio = 0.3;                        // чутливіший
        o.CircuitBreaker.MinimumThroughput = 10;
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
        LogCircuit(o, sp, "catalog-api");
    });

// ---- Reviews — НЕКРИТИЧНИЙ: швидко здатися й повернути часткову відповідь (warnings, isPartial). ----
builder.Services.AddGrpcClient<ReviewsGrpc.ReviewsGrpcClient>(o => o.Address = new Uri("https+http://reviews-api"))
    .ConfigureChannel(channel => channel.ServiceConfig = GrpcRetry(maxAttempts: 2))
    .AddInterceptor<CorrelationIdClientInterceptor>()
    .RemoveAllResilienceHandlers()
    .AddStandardResilienceHandler()
    .Configure((o, sp) =>
    {
        o.Retry.MaxRetryAttempts = 1;
        o.Retry.Delay = TimeSpan.FromMilliseconds(200);
        o.Retry.BackoffType = DelayBackoffType.Exponential;
        o.Retry.UseJitter = true;
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(1.5);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(4);    // 1.5 с × 2 спроби + затримка
        o.CircuitBreaker.FailureRatio = 0.7;                        // менш чутливий: часткові відмови допустимі
        o.CircuitBreaker.MinimumThroughput = 10;
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(10);
        LogCircuit(o, sp, "reviews-api");
    });

// ---- Клієнти gRPC Health Checking Protocol: без повторів — health check має швидко показати реальний стан. ----
foreach (var service in new[] { "orders-api", "catalog-api", "reviews-api" })
{
    builder.Services.AddGrpcClient<Health.HealthClient>($"{service}-health", o => o.Address = new Uri($"https+http://{service}"))
        .RemoveAllResilienceHandlers();
}

// Redis для кешування агрегованих відповідей (ConnectionStrings__redis від AppHost).
// Вбудований health check Aspire вимкнено — замість нього AddRedis з Degraded (кеш необов'язковий).
builder.AddRedisDistributedCache("redis", s => s.DisableHealthChecks = true);

// ---- Health checks (Лаб. 07): залежності Aggregator з тегом "ready" → /health/ready з JSON-деталями ----
builder.Services.AddHealthChecks()
    .AddTypeActivatedCheck<GrpcDependencyHealthCheck>("orders-api",
        failureStatus: HealthStatus.Unhealthy, tags: ["grpc", "downstream", "ready"], timeout: TimeSpan.FromSeconds(3), args: "orders-api")
    .AddTypeActivatedCheck<GrpcDependencyHealthCheck>("catalog-api",
        failureStatus: HealthStatus.Unhealthy, tags: ["grpc", "downstream", "ready"], timeout: TimeSpan.FromSeconds(3), args: "catalog-api")
    .AddTypeActivatedCheck<GrpcDependencyHealthCheck>("reviews-api",
        failureStatus: HealthStatus.Degraded,       // некритичний: без відгуків картка все одно збирається
        tags: ["grpc", "downstream", "ready"], timeout: TimeSpan.FromSeconds(3), args: "reviews-api")
    .AddRedis(
        redisConnectionString: builder.Configuration.GetConnectionString("redis") ?? "localhost:6379",
        name: "redis-cache",
        failureStatus: HealthStatus.Degraded,       // кеш необов'язковий
        tags: ["cache", "redis", "ready"],
        timeout: TimeSpan.FromSeconds(3));

builder.Services.AddScoped<OrderDetailsAggregator>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();                      // /health, /alive, /health/live, /health/ready, /health/startup
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/api/order-cards/{orderId:long}", async (long orderId, OrderDetailsAggregator aggregator, CancellationToken ct) =>
    {
        if (orderId <= 0) return Results.Problem(statusCode: 400, title: "orderId must be positive");
        try
        {
            var card = await aggregator.GetOrderCardAsync(orderId, ct);
            return card is null
                ? Results.Problem(statusCode: 404, title: "Order not found", detail: $"Order {orderId} was not found")
                : Results.Ok(card);
        }
        catch (RpcException ex)
        {
            // Без замовлення картки немає: відмова обов'язкового сервісу → 502, а не 500.
            return Results.Problem(statusCode: 502, title: "Orders service unavailable", detail: ex.Status.Detail);
        }
        catch (Polly.CircuitBreaker.BrokenCircuitException)
        {
            // Ланцюг розімкнено: fail-fast без очікування таймауту.
            return Results.Problem(statusCode: 503, title: "Orders service temporarily unavailable (circuit open)");
        }
    })
    .WithName("GetOrderCard")
    .Produces<OrderCardDto>()
    .ProducesProblem(400)
    .ProducesProblem(404)
    .ProducesProblem(502)
    .ProducesProblem(503);

app.Run();
