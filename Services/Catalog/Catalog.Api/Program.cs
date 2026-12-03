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

app.MapDefaultEndpoints();            // CorrelationId + request logging (RequestPath, UserId) + /health, /alive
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
