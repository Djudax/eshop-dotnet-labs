using Orders.Api.Infrastructure;
using Orders.Bll;

var builder = WebApplication.CreateBuilder(args);

// Інтеграція в платформу (Лаб. 05): Serilog, OpenTelemetry, CorrelationId, health checks — з ServiceDefaults.
builder.AddServiceDefaults();

// Рядок підключення з appsettings.json; Aspire перевизначає його змінною ConnectionStrings__OrdersDb.
var connectionString = builder.Configuration.GetConnectionString("OrdersDb")
    ?? throw new InvalidOperationException("Connection string 'OrdersDb' is missing");

builder.Services.AddOrdersBll(connectionString, builder.Configuration["AutoMapper:LicenseKey"]);   // UoW (Scoped) + сервіси + AutoMapper

builder.Services.AddPlatformGrpc(builder.Environment.IsDevelopment());   // gRPC для Aggregator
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
app.MapDefaultEndpoints();            // CorrelationId + request logging + /health, /alive
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapGrpcService<Orders.Api.Grpc.OrdersGrpcService>();
app.Run();

public partial class Program;
