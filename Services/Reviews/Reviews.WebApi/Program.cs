using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Driver;
using Reviews.Application;
using Reviews.Infrastructure.Persistence;
using Reviews.WebApi.HealthChecks;
using Reviews.WebApi.Metrics;
using Reviews.Infrastructure;
using Reviews.WebApi;

var builder = WebApplication.CreateBuilder(args);

// Інтеграція в платформу (Лаб. 05): Serilog, OpenTelemetry (вкл. MongoDB), CorrelationId, health checks.
builder.AddServiceDefaults();

// Рядок підключення: ім'я = ім'я ресурсу AddDatabase("ReviewsDb") в AppHost → Aspire передає ConnectionStrings__ReviewsDb.
var connectionString = builder.Configuration.GetConnectionString("ReviewsDb")
    ?? throw new InvalidOperationException("Connection string 'ReviewsDb' is missing");

// DI-метод на кожен шар: Application → Infrastructure → WebApi
builder.Services
    .AddApplication(builder.Configuration["AutoMapper:LicenseKey"])
    .AddInfrastructure(builder.Configuration, connectionString)
    .AddWebApi();
builder.Services.AddPlatformGrpc(builder.Environment.IsDevelopment());   // gRPC для Aggregator
builder.Services.AddGrpcHealthChecks();                                  // стандартний gRPC Health Checking Protocol

// Бізнес-метрики (Лаб. 07): Meter "Reviews.WebApi" через IMeterFactory; Singleton.
builder.Services.AddSingleton<ReviewMetrics>();

// Health checks (Лаб. 07): MongoDB ping через зареєстрований IMongoClient (той самий Singleton, що в MongoDbContext).
builder.Services.AddSingleton<IMongoClient>(sp => sp.GetRequiredService<MongoDbContext>().Client);
builder.Services.AddHealthChecks()
    .AddMongoDb(
        sp => sp.GetRequiredService<IMongoClient>(),
        name: "reviews-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "mongodb", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddCheck<ReviewsStartupHealthCheck>("reviews-startup", tags: ["startup"]);

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGrpcService<Reviews.WebApi.Grpc.ReviewsGrpcService>();
app.MapGrpcHealthChecksService();     // grpc.health.v1.Health/Check — для health check в Aggregator
app.Run();

public partial class Program;
