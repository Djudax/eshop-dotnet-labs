using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Спільні налаштування всіх сервісів платформи: Serilog (+ експорт логів в OTLP), OpenTelemetry
/// (трасування HTTP, SQL, EF Core, MongoDB, власні ActivitySource), CorrelationId, service discovery,
/// стандартна стійкість HttpClient і health checks. Сервіс підключає це двома рядками:
/// builder.AddServiceDefaults(); app.MapDefaultEndpoints();
/// </summary>
public static class Extensions
{
    /// <summary>Імена власних ActivitySource сервісів (бізнес-spans).</summary>
    public static readonly string[] ActivitySources =
        ["Orders.*", "Catalog.*", "Reviews.*", "Platform.*", "MongoDB.Driver.Core.Extensions.DiagnosticSources"];

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureSerilog();
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CorrelationIdDelegatingHandler>();
        builder.Services.AddTransient<CorrelationIdClientInterceptor>();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();                        // retry + circuit breaker + timeout
            http.AddServiceDiscovery();                                 // https+http://catalog-api → реальна адреса
            http.AddHttpMessageHandler<CorrelationIdDelegatingHandler>();   // X-Correlation-ID у вихідні запити
        });
        return builder;
    }

    public static TBuilder ConfigureSerilog<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? builder.Environment.ApplicationName;
        var isDevelopment = builder.Environment.IsDevelopment();

        // Логи OpenTelemetry (OTLP → Aspire Dashboard) з прив'язкою до TraceId/SpanId.
        builder.Logging.AddOpenTelemetry(o =>
        {
            o.IncludeFormattedMessage = true;
            o.IncludeScopes = true;
        });

        // writeToProviders: true — Serilog передає події також зареєстрованим ILoggerProvider (у т.ч. OpenTelemetry).
        builder.Services.AddSerilog((sp, cfg) =>
        {
            cfg.ReadFrom.Configuration(builder.Configuration)          // перевизначення рівнів з appsettings*.json
               .ReadFrom.Services(sp)
               // Рівні за середовищем: Development — Debug, інакше — Information; шум фреймворку — Warning.
               .MinimumLevel.Is(isDevelopment ? LogEventLevel.Debug : LogEventLevel.Information)
               .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
               .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
               .Enrich.FromLogContext()
               .Enrich.WithProperty("ServiceName", serviceName)
               .Enrich.WithEnvironmentName()
               .Enrich.WithMachineName()
               .Enrich.WithThreadId();

            if (isDevelopment)
                cfg.WriteTo.Console(outputTemplate:
                    "[{Timestamp:HH:mm:ss} {Level:u3}] {ServiceName} [{CorrelationId}] {SourceContext}: {Message:lj}{NewLine}{Exception}");
            else
                cfg.WriteTo.Console(new CompactJsonFormatter());       // структурований JSON для збирачів логів
        }, writeToProviders: true);
        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("Orders.*", "Catalog.*", "Reviews.*", "Platform.*")
                .AddMeter("Platform.Cache"))                            // cache.hits / cache.misses (L1/L2)
            .WithTracing(tracing => tracing
                .AddSource(builder.Environment.ApplicationName)
                .AddSource(ActivitySources)
                .AddAspNetCoreInstrumentation(o => o.Filter = ctx =>
                    !ctx.Request.Path.StartsWithSegments(HealthEndpointPath) && !ctx.Request.Path.StartsWithSegments(AlivenessEndpointPath))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation()                          // ADO.NET / Dapper (Orders)
                .AddEntityFrameworkCoreInstrumentation());              // EF Core (Catalog)

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        return builder;
    }

    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);
        return builder;
    }

    /// <summary>Логування запитів і health-ендпоінти. CorrelationIdMiddleware підключається явно в Program.cs ПЕРЕД цим викликом.</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.UseSerilogRequestLogging(o => o.EnrichDiagnosticContext = (diag, http) =>
        {
            diag.Set("RequestPath", http.Request.Path.Value);
            diag.Set("CorrelationId", http.Items[CorrelationIdMiddleware.ItemKey]);
            diag.Set("UserId", http.User.Identity?.Name ?? "anonymous");
        });

        app.MapHealthChecks(HealthEndpointPath);
        app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
        return app;
    }
}
