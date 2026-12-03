using Serilog.Context;

namespace Catalog.Api.Infrastructure;

/// <summary>Бере X-Correlation-ID із запиту (або генерує), повертає у відповіді й додає в LogContext.</summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext http)
    {
        var correlationId = http.Request.Headers.TryGetValue(HeaderName, out var v) && !string.IsNullOrWhiteSpace(v)
            ? v.ToString()
            : Guid.NewGuid().ToString("N");

        http.Items[ItemKey] = correlationId;
        http.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("RequestPath", http.Request.Path.Value))
        using (LogContext.PushProperty("UserId", http.User.Identity?.Name ?? "anonymous"))
            await next(http);
    }
}
