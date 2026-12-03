using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();                                  // Serilog, OTel, CorrelationId, discovery

// Маршрути й кластери — у appsettings.json (секція ReverseProxy); адреси кластерів —
// логічні імена сервісів Aspire (http://orders-api), їх розв'язує service discovery.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(ctx =>
    {
        // Прокидаємо CorrelationId у downstream-сервіс.
        ctx.AddRequestTransform(t =>
        {
            if (t.HttpContext.Items[CorrelationIdMiddleware.ItemKey] is string id)
                t.ProxyRequest.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, id);
            return ValueTask.CompletedTask;
        });
    });

var app = builder.Build();

// CorrelationId ПЕРЕД MapReverseProxy: Gateway — перша точка входу, тут id генерується (або береться з запиту),
// кладеться в LogContext і відповідь, а трансформація нижче прокидає його в downstream-сервіс.
app.UseMiddleware<CorrelationIdMiddleware>();
app.MapDefaultEndpoints();
app.MapGet("/", () => Results.Ok(new { service = "api-gateway", routes = new[] { "/orders", "/catalog", "/reviews", "/aggregator" } }));

app.MapReverseProxy(pipeline =>
{
    // Логування маршрутизації: який маршрут/кластер обрано і скільки тривало проксіювання.
    pipeline.Use(async (http, next) =>
    {
        var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Gateway.Routing");
        var proxy = http.GetReverseProxyFeature();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        await next();
        logger.LogInformation("Routed {Method} {Path} via {RouteId} -> {ClusterId} ({Destination}) = {StatusCode} in {ElapsedMs:0.0} ms",
            http.Request.Method, http.Request.Path, proxy.Route.Config.RouteId, proxy.Cluster?.Config.ClusterId,
            proxy.ProxiedDestination?.Model.Config.Address, http.Response.StatusCode,
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    });
});

app.Run();
