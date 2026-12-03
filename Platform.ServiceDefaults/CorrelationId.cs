using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Serilog.Context;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Вхідна сторона: читає X-Correlation-ID (або генерує), кладе в HttpContext.Items, заголовок відповіді,
/// Serilog LogContext і тег поточного span-а, щоб логи й трейси одного бізнес-запиту зв'язувалися.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";

    public async Task InvokeAsync(HttpContext http)
    {
        var correlationId = http.Request.Headers.TryGetValue(HeaderName, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.ToString()
            : Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

        http.Items[ItemKey] = correlationId;
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });
        Activity.Current?.SetTag("correlation.id", correlationId);

        using (LogContext.PushProperty("CorrelationId", correlationId))
        using (LogContext.PushProperty("RequestPath", http.Request.Path.Value))
            await next(http);
    }
}

/// <summary>Вихідна сторона: прокидає CorrelationId поточного запиту в усі виклики HttpClient (Aggregator → сервіси).</summary>
public sealed class CorrelationIdDelegatingHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var correlationId = accessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string
                            ?? Activity.Current?.TraceId.ToString();
        if (correlationId is not null && !request.Headers.Contains(CorrelationIdMiddleware.HeaderName))
            request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);
        return base.SendAsync(request, ct);
    }
}
