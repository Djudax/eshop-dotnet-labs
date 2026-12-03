using Catalog.Grpc;
using Grpc.Core;
using Orders.Grpc;
using Platform.Aggregator;
using Reviews.Grpc;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();          // service discovery, resilience, CorrelationId-handler, OTel

// Типізовані gRPC-клієнти; адреса — логічне ім'я ресурсу Aspire, розв'язує service discovery.
// Клієнти створюються через фабрику HttpClient → діють resilience і CorrelationIdDelegatingHandler з ServiceDefaults;
// CorrelationIdClientInterceptor додатково кладе X-Correlation-Id у gRPC Metadata кожного виклику.
builder.Services.AddGrpcClient<OrdersGrpc.OrdersGrpcClient>(o => o.Address = new Uri("https+http://orders-api"))
    .AddInterceptor<CorrelationIdClientInterceptor>();
builder.Services.AddGrpcClient<CatalogGrpc.CatalogGrpcClient>(o => o.Address = new Uri("https+http://catalog-api"))
    .AddInterceptor<CorrelationIdClientInterceptor>();
builder.Services.AddGrpcClient<ReviewsGrpc.ReviewsGrpcClient>(o => o.Address = new Uri("https+http://reviews-api"))
    .AddInterceptor<CorrelationIdClientInterceptor>();

// Redis для кешування агрегованих відповідей (ConnectionStrings__redis від AppHost).
builder.AddRedisDistributedCache("redis");   // префікси ключів: catalog:* / aggregator:*

builder.Services.AddScoped<OrderDetailsAggregator>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();   // X-Correlation-ID: з запиту або новий → LogContext + відповідь
app.MapDefaultEndpoints();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/api/order-cards/{orderId:long}", async (long orderId, OrderDetailsAggregator aggregator, CancellationToken ct) =>
    {
        if (orderId <= 0) return Results.Problem(statusCode: 400, title: "orderId must be positive");
        try
        {
            var card = await aggregator.GetOrderCardAsync(orderId, ct);
            return card is null
                ? Results.Problem(statusCode: 404, title: "Order not found", detail: $"Order {orderId} was not found")
                : Results.Ok(card);
        }
        catch (RpcException ex)
        {
            // Без замовлення картки немає: відмова обов'язкового сервісу → 502, а не 500.
            return Results.Problem(statusCode: 502, title: "Orders service unavailable", detail: ex.Status.Detail);
        }
    })
    .WithName("GetOrderCard")
    .Produces<OrderCardDto>()
    .ProducesProblem(400)
    .ProducesProblem(404)
    .ProducesProblem(502);

app.Run();
