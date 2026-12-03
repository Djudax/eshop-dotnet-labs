using Reviews.Application;
using Reviews.Infrastructure;
using Reviews.WebApi;

var builder = WebApplication.CreateBuilder(args);

// Інтеграція в платформу (Лаб. 05): Serilog, OpenTelemetry (вкл. MongoDB), CorrelationId, health checks.
builder.AddServiceDefaults();

// DI-метод на кожен шар: Application → Infrastructure → WebApi
builder.Services
    .AddApplication(builder.Configuration["AutoMapper:LicenseKey"])
    .AddInfrastructure(builder.Configuration)
    .AddWebApi();

var app = builder.Build();

app.MapDefaultEndpoints();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.Run();

public partial class Program;
