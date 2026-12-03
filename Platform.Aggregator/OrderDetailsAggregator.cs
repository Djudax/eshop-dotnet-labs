using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Catalog.Grpc;
using Grpc.Core;
using Microsoft.Extensions.Caching.Distributed;
using Orders.Grpc;
using Reviews.Grpc;
using StackExchange.Redis;

namespace Platform.Aggregator;

// ---------- Композитний DTO під бізнес-сценарій «картка замовлення для клієнта» ----------
// Це НЕ копія DTO окремих сервісів: позиція замовлення (Orders) збагачена вкладеними даними
// Каталогу (актуальна ціна, наявність, фото) і Відгуків (рейтинг), плюс перелік попереджень Warnings.
// Серіалізація: camelCase (JsonPropertyName), null-поля не пишуться (JsonIgnore WhenWritingNull) —
// відсутня частина просто зникає з відповіді, а причина — у warnings.
public record OrderCardDto(
    [property: JsonPropertyName("orderId")] long OrderId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("orderDate")] DateTime OrderDate,
    [property: JsonPropertyName("totalAmount")] decimal TotalAmount,
    [property: JsonPropertyName("lines")] IReadOnlyList<OrderCardLineDto> Lines,
    [property: JsonPropertyName("warnings")] IReadOnlyList<string> Warnings,
    [property: JsonPropertyName("isPartial")] bool IsPartial);

public record OrderCardLineDto(
    [property: JsonPropertyName("productId")] long ProductId,
    [property: JsonPropertyName("productName")] string ProductName,          // знімок із замовлення (Orders)
    [property: JsonPropertyName("units")] int Units,
    [property: JsonPropertyName("unitPrice")] decimal UnitPrice,
    [property: JsonPropertyName("lineTotal")] decimal LineTotal,
    [property: JsonPropertyName("catalog"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CatalogInfoDto? Catalog,                                                 // вкладене з Catalog (null → не серіалізується)
    [property: JsonPropertyName("rating"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    RatingInfoDto? Rating);                                                  // вкладене з Reviews (null → не серіалізується)

public record CatalogInfoDto(
    [property: JsonPropertyName("currentPrice")] decimal CurrentPrice,
    [property: JsonPropertyName("inStock")] bool InStock,
    [property: JsonPropertyName("brand"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Brand,
    [property: JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description,
    [property: JsonPropertyName("imageUrl"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImageUrl,
    [property: JsonPropertyName("priceChanged")] bool PriceChanged);

public record RatingInfoDto(
    [property: JsonPropertyName("average")] double Average,
    [property: JsonPropertyName("reviewsCount")] long ReviewsCount,
    [property: JsonPropertyName("latestReviews")] IReadOnlyList<string> LatestReviews);

/// <summary>
/// Агрегатор на gRPC: замовлення → паралельно (Task.WhenAll) Каталог (batch) і Відгуки (по товару).
/// Повна відповідь кешується в Redis на 45 с (перевірка ДО gRPC-викликів); часткові — не кешуються.
/// </summary>
public sealed class OrderDetailsAggregator(
    OrdersGrpc.OrdersGrpcClient orders,
    CatalogGrpc.CatalogGrpcClient catalog,
    ReviewsGrpc.ReviewsGrpcClient reviews,
    IDistributedCache cache,
    ILogger<OrderDetailsAggregator> logger)
{
    public static readonly ActivitySource Activity = new("Platform.Aggregator");
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(45);
    // Дедлайни узгоджені з TotalRequestTimeout resilience-обробників (Program.cs): критичні — довше, Відгуки — швидко здаються.
    private static readonly TimeSpan CriticalDeadline = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ReviewsDeadline = TimeSpan.FromSeconds(4);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string CacheKey(long orderId) => $"aggregator:order-card:{orderId}";

    public async Task<OrderCardDto?> GetOrderCardAsync(long orderId, CancellationToken ct)
    {
        using var span = Activity.StartActivity("aggregate.order-card");
        span?.SetTag("order.id", orderId);

        // 1. Кеш агрегованої відповіді — до будь-яких gRPC-викликів.
        var cached = await TryGetCachedAsync(orderId, ct);
        if (cached is not null)
        {
            span?.SetTag("cache.hit", true);
            return cached;
        }

        // 2. Замовлення — обов'язкова частина (NotFound → 404, Unavailable → 502 на рівні ендпоінта).
        OrderReply order;
        try
        {
            order = await TimedAsync("orders.GetOrder",
                () => orders.GetOrderAsync(new GetOrderRequest { Id = orderId }, deadline: Deadline(), cancellationToken: ct).ResponseAsync);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }

        var warnings = new List<string>();
        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();

        // 3. Паралельно: один batch-виклик Каталогу + виклик Відгуків на кожен товар.
        var catalogTask = SafeAsync("catalog.GetProductsByIds", async () =>
        {
            var request = new GetProductsByIdsRequest();
            request.Ids.AddRange(productIds.Select(id => (int)id));
            return await catalog.GetProductsByIdsAsync(request, deadline: Deadline(), cancellationToken: ct).ResponseAsync;
        }, warnings);

        var reviewTasks = productIds.Select(id => SafeAsync($"reviews.GetProductReviews:{id}",
            () => reviews.GetProductReviewsAsync(new GetProductReviewsRequest { ProductId = id, Take = 3 },
                deadline: ReviewsCallDeadline(), cancellationToken: ct).ResponseAsync, warnings)).ToList();

        await Task.WhenAll(reviewTasks.Cast<Task>().Append(catalogTask));
        var catalogReply = await catalogTask;
        var reviewReplies = await Task.WhenAll(reviewTasks);

        var products = catalogReply?.Products.ToDictionary(p => (long)p.Id) ?? new Dictionary<long, ProductReply>();
        var ratings = reviewReplies.Where(r => r is not null).ToDictionary(r => r!.ProductId, r => r!);
        if (catalogReply is not null)
            foreach (var missing in catalogReply.NotFoundIds) warnings.Add($"catalog: product {missing} no longer exists");

        var lines = order.Items.Select(i =>
        {
            var unitPrice = Dec(i.UnitPrice);
            products.TryGetValue(i.ProductId, out var p);
            ratings.TryGetValue(i.ProductId, out var r);
            return new OrderCardLineDto(
                i.ProductId, i.ProductName, i.Units, unitPrice, unitPrice * i.Units - Dec(i.Discount),
                p is null ? null : new CatalogInfoDto(Dec(p.Price), p.AvailableStock > 0, p.BrandName, p.Description,
                    p.Images.FirstOrDefault(), Dec(p.Price) != unitPrice),
                r is null ? null : new RatingInfoDto(r.AverageRating, r.TotalCount, r.Latest.Select(x => x.Text).ToList()));
        }).ToList();

        var card = new OrderCardDto(order.Id, order.Status, order.OrderDate.ToDateTime(), Dec(order.TotalAmount),
            lines, warnings, warnings.Count > 0);

        // 4. Кешуємо лише повну відповідь: часткову не можна віддавати іншим клієнтам 45 секунд.
        if (!card.IsPartial) await TrySetCachedAsync(orderId, card, ct);

        span?.SetTag("aggregate.partial", card.IsPartial);
        logger.LogInformation("Order card {OrderId} aggregated: {LinesCount} lines, {WarningsCount} warnings",
            orderId, lines.Count, warnings.Count);
        return card;
    }

    private static DateTime Deadline() => DateTime.UtcNow.Add(CriticalDeadline);
    private static DateTime ReviewsCallDeadline() => DateTime.UtcNow.Add(ReviewsDeadline);
    private static decimal Dec(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    /// <summary>Логує кожен gRPC-виклик з тривалістю і статусом.</summary>
    private async Task<T> TimedAsync<T>(string call, Func<Task<T>> action)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await action();
            logger.LogInformation("gRPC call {GrpcCall} succeeded in {ElapsedMs:0.0} ms", call, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return result;
        }
        catch (RpcException ex)
        {
            logger.LogWarning("gRPC call {GrpcCall} failed with {GrpcStatus} after {ElapsedMs:0.0} ms", call, ex.StatusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }

    /// <summary>Часткова відмова: Unavailable / DeadlineExceeded / інші RpcException → попередження замість 500.</summary>
    private async Task<T?> SafeAsync<T>(string call, Func<Task<T>> action, List<string> warnings) where T : class
    {
        try { return await TimedAsync(call, action); }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.Unavailable or StatusCode.DeadlineExceeded
                                          or StatusCode.Internal or StatusCode.NotFound or StatusCode.ResourceExhausted)
        {
            lock (warnings) warnings.Add($"{call}: {ex.StatusCode}");
            return null;
        }
    }

    private async Task<OrderCardDto?> TryGetCachedAsync(long orderId, CancellationToken ct)
    {
        try
        {
            var bytes = await cache.GetAsync(CacheKey(orderId), ct);
            if (bytes is null)
            {
                logger.LogInformation("Cache miss {CacheKey}, calling services via gRPC", CacheKey(orderId));
                return null;
            }
            logger.LogInformation("Order card {OrderId} served from Redis cache", orderId);
            return JsonSerializer.Deserialize<OrderCardDto>(bytes, Json);
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException)
        {
            // Graceful degradation: Redis недоступний → збираємо картку через gRPC, запит не провалюється.
            logger.LogWarning(ex, "Redis unavailable, falling back to gRPC services for {CacheKey}", CacheKey(orderId));
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Redis error for order card {OrderId}, falling back to gRPC services", orderId);
            return null;
        }
    }

    private async Task TrySetCachedAsync(long orderId, OrderCardDto card, CancellationToken ct)
    {
        try
        {
            await cache.SetAsync(CacheKey(orderId), JsonSerializer.SerializeToUtf8Bytes(card, Json),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheTtl }, ct);
        }
        catch (Exception ex) when (ex is RedisConnectionException or RedisTimeoutException)
        {
            logger.LogWarning(ex, "Redis unavailable, value for {CacheKey} not cached", CacheKey(orderId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to cache order card {OrderId}", orderId);
        }
    }
}
