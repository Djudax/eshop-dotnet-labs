using Catalog.Api.Infrastructure;
using Catalog.Bll;
using Catalog.Dal.Seeding;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("CatalogDb")
    ?? throw new InvalidOperationException("Connection string 'CatalogDb' is missing");

// Serilog: рівні й sink-и — у appsettings.json (секція "Serilog"); SQL-команди EF Core — Information,
// щоб у лозі було видно: eager = 1 запит, explicit = 2 запити.
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Information)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Service", "catalog-api"));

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

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging(o => o.EnrichDiagnosticContext = (diag, http) =>
{
    diag.Set("RequestPath", http.Request.Path);
    diag.Set("UserId", http.User.Identity?.Name ?? "anonymous");
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.Run();

public partial class Program;
