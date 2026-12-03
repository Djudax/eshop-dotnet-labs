using Reviews.Application;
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
app.Run();

public partial class Program;
