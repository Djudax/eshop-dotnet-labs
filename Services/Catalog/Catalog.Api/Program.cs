using Catalog.Api.Infrastructure;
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
});

// L2-кеш: IDistributedCache поверх Redis через Aspire-інтеграцію (ConnectionStrings__redis від AppHost).
builder.AddRedisDistributedCache("redis");   // префікси ключів: catalog:* / aggregator:*

// gRPC (HTTP/2) для міжсервісних викликів; interceptor логування — з ServiceDefaults.
builder.Services.AddPlatformGrpc(builder.Environment.IsDevelopment());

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

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();            // CorrelationId + request logging (RequestPath, UserId) + /health, /alive
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGrpcService<Catalog.Api.Grpc.CatalogGrpcService>();
app.Run();

public partial class Program;
