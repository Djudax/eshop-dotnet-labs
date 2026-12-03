using Catalog.Api.HealthChecks;
using Catalog.Api.Infrastructure;
using Catalog.Api.Metrics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Catalog.Bll;
using Catalog.Dal.Seeding;

var builder = WebApplication.CreateBuilder(args);

// Інтеграція в платформу (Лаб. 05): Serilog (рівні — appsettings.json), OpenTelemetry, CorrelationId,
// health checks — з Platform.ServiceDefaults. SQL-команди EF Core логуються (Information) і трасуються.
builder.AddServiceDefaults();

var connectionString = builder.Configuration.GetConnectionString("CatalogDb")
    ?? throw new InvalidOperationException("Connection string 'CatalogDb' is missing");

builder.Services.AddCatalogBll(connectionString, builder.Configuration["AutoMapper:LicenseKey"]);

// L1-кеш: IMemoryCache з обмеженням розміру (у «одиницях» Size записів; кожен запис має Size = 1)
// і витісненням 20% найстаріших/низькопріоритетних записів при переповненні.
builder.Services.AddMemoryCache(o =>
{
    o.SizeLimit = 10_000;
    o.CompactionPercentage = 0.2;
    o.TrackStatistics = true;            // для gauge catalog.cache.l1.entries
});

// L2-кеш: IDistributedCache поверх Redis через Aspire-інтеграцію (ConnectionStrings__redis від AppHost).
// Вбудований health check Aspire-інтеграції вимкнено: він повертає Unhealthy, а кеш — НЕобов'язкова залежність;
// замість нього нижче явний AddRedis(...) з failureStatus Degraded.
builder.AddRedisDistributedCache("redis", s => s.DisableHealthChecks = true);   // префікси ключів: catalog:* / aggregator:*

// gRPC (HTTP/2) для міжсервісних викликів; interceptor логування — з ServiceDefaults.
builder.Services.AddPlatformGrpc(builder.Environment.IsDevelopment());
builder.Services.AddGrpcHealthChecks();                                  // стандартний gRPC Health Checking Protocol

// Бізнес-метрики (Лаб. 07): Meter "Catalog.Api" через IMeterFactory; Singleton.
builder.Services.AddSingleton<CatalogMetrics>();

// Health checks (Лаб. 07): "self" (live) — з ServiceDefaults; тут — залежності для readiness і startup-probe.
var redisConnectionString = builder.Configuration.GetConnectionString("redis") ?? "localhost:6379";
var startupCheck = new CatalogStartupHealthCheck();
builder.Services.AddHealthChecks()
    .AddSqlServer(
        connectionString: connectionString,                  // = GetConnectionString("CatalogDb")
        healthQuery: "SELECT 1;",                            // легка перевірка
        name: "catalog-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "sql", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddRedis(
        redisConnectionString: redisConnectionString,        // PING
        name: "redis-cache",
        failureStatus: HealthStatus.Degraded,                // кеш необов'язковий: сервіс читає з БД
        tags: ["cache", "redis", "ready"],
        timeout: TimeSpan.FromSeconds(3))
    .AddCheck("catalog-startup", startupCheck, tags: ["startup"]);

// Прогрівання кешу довідників (категорії, популярні товари) на старті й періодично.
builder.Services.AddHostedService<Catalog.Bll.Caching.CacheWarmupService>();

builder.Services.AddControllers();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
    ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.Items[CorrelationIdMiddleware.ItemKey];
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Міграції + програмний сідінг (вимикається в production або через Seeding:Enabled=false — CI/CD).
var seed = !app.Environment.IsProduction() && app.Configuration.GetValue("Seeding:Enabled", true);
if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
    await DbInitializer.MigrateAndSeedAsync(app.Services, seed);
startupCheck.MarkReady();              // /health/startup → Healthy після міграцій

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();            // CorrelationId + request logging + /health, /alive, /health/live, /health/ready, /health/startup
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGrpcService<Catalog.Api.Grpc.CatalogGrpcService>();
app.MapGrpcHealthChecksService();     // grpc.health.v1.Health/Check — для health check в Aggregator
app.Run();

public partial class Program;
