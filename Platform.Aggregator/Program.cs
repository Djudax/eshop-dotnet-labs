using Platform.Aggregator;
using Platform.Aggregator.Clients;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();          // discovery + resilience + CorrelationId handler для всіх HttpClient

// Typed HttpClients: BaseAddress — логічні імена ресурсів Aspire.
builder.Services.AddHttpClient<OrdersClient>(c => c.BaseAddress = new Uri("https+http://orders-api"));
builder.Services.AddHttpClient<CatalogClient>(c => c.BaseAddress = new Uri("https+http://catalog-api"));
builder.Services.AddHttpClient<ReviewsClient>(c => c.BaseAddress = new Uri("https+http://reviews-api"));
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

app.MapDefaultEndpoints();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment()) { app.UseSwagger(); app.UseSwaggerUI(); }

app.MapGet("/api/order-cards/{orderId:long}", async (long orderId, OrderDetailsAggregator aggregator, CancellationToken ct) =>
    {
        try
        {
            var card = await aggregator.GetOrderCardAsync(orderId, ct);
            return card is null
                ? Results.Problem(statusCode: 404, title: "Order not found", detail: $"Order {orderId} was not found")
                : Results.Ok(card);
        }
        catch (HttpRequestException ex)
        {
            return Results.Problem(statusCode: 502, title: "Orders service unavailable", detail: ex.Message);
        }
    })
    .WithName("GetOrderCard")
    .Produces<OrderCardDto>()
    .ProducesProblem(404)
    .ProducesProblem(502);

app.Run();
