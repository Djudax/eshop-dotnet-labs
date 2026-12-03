using HealthChecks.SqlServer;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Orders.Api.HealthChecks;
using Orders.Api.Infrastructure;
using Orders.Api.Metrics;
using Orders.Bll;

var builder = WebApplication.CreateBuilder(args);

// Інтеграція в платформу (Лаб. 05): Serilog, OpenTelemetry, CorrelationId, health checks — з ServiceDefaults.
builder.AddServiceDefaults();

// Рядок підключення з appsettings.json; Aspire перевизначає його змінною ConnectionStrings__OrdersDb.
var connectionString = builder.Configuration.GetConnectionString("OrdersDb")
    ?? throw new InvalidOperationException("Connection string 'OrdersDb' is missing");

builder.Services.AddOrdersBll(connectionString, builder.Configuration["AutoMapper:LicenseKey"]);   // UoW (Scoped) + сервіси + AutoMapper

builder.Services.AddPlatformGrpc(builder.Environment.IsDevelopment());   // gRPC для Aggregator
builder.Services.AddGrpcHealthChecks();                                  // стандартний gRPC Health Checking Protocol

// Бізнес-метрики (Лаб. 07): Meter "Orders.Api" через IMeterFactory; Singleton на весь час роботи застосунку.
builder.Services.AddSingleton<OrderMetrics>();

// Health checks (Лаб. 07). "self" (тег live) додає ServiceDefaults; тут — залежності для readiness.
builder.Services.AddHealthChecks()
    .AddSqlServer(
        connectionString: connectionString,                  // = GetConnectionString("OrdersDb")
        healthQuery: "SELECT 1;",                            // легка перевірка, без важких запитів
        name: "orders-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "sql", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddCheck<OrdersStartupHealthCheck>("orders-startup", tags: ["startup"]);
builder.Services.AddControllers();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
    ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.Items[CorrelationIdMiddleware.ItemKey];
});
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();            // request logging + /health, /alive, /health/live, /health/ready, /health/startup
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGrpcService<Orders.Api.Grpc.OrdersGrpcService>();
app.MapGrpcHealthChecksService();     // grpc.health.v1.Health/Check — для health check в Aggregator
app.Run();

public partial class Program;
