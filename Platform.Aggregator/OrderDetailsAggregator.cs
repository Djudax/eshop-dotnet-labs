using System.Diagnostics;
using Platform.Aggregator.Clients;

namespace Platform.Aggregator;

// ---------- Композитний DTO під бізнес-сценарій «картка замовлення» ----------
// Не копія DTO сервісів: вкладені дані трьох сервісів + перелік попереджень про часткові відмови.
// Серіалізація: camelCase, null-поля не пишуться (див. ConfigureHttpJsonOptions у Program.cs).
public record OrderCardDto(
    long OrderId,
    string Status,
    DateTime OrderDate,
    decimal TotalAmount,
    IReadOnlyList<OrderCardLineDto> Lines,
    IReadOnlyList<string> Warnings,
    bool IsPartial);

public record OrderCardLineDto(
    long ProductId,
    string ProductName,          // знімок із замовлення
    int Units,
    decimal UnitPrice,
    decimal LineTotal,
    CatalogInfoDto? Catalog,     // актуальні дані з Каталогу (null, якщо Каталог недоступний)
    RatingInfoDto? Rating);      // відгуки (null, якщо сервіс Відгуків недоступний)

public record CatalogInfoDto(decimal CurrentPrice, bool InStock, string? Brand, string? Description, string? ImageUrl, bool PriceChanged);

public record RatingInfoDto(double? Average, long ReviewsCount, IReadOnlyList<string> LatestReviews);

public sealed class OrderDetailsAggregator(
    OrdersClient orders, CatalogClient catalog, ReviewsClient reviews, ILogger<OrderDetailsAggregator> logger)
{
    public static readonly ActivitySource Activity = new("Platform.Aggregator");

    public async Task<OrderCardDto?> GetOrderCardAsync(long orderId, CancellationToken ct)
    {
        using var span = Activity.StartActivity("aggregate.order-card");
        span?.SetTag("order.id", orderId);

        // Замовлення — обов'язкова частина: без нього картки немає (404 / 502 на рівні ендпоінта).
        var order = await TimedAsync("orders", () => orders.GetOrderAsync(orderId, ct));
        if (order is null) return null;

        var warnings = new List<string>();
        var productIds = order.Items.Select(i => i.ProductId).Distinct().ToList();

        // Паралельні виклики Каталогу й Відгуків для всіх товарів; кожен ізольований від відмов.
        var catalogTasks = productIds.Select(id => SafeAsync($"catalog:{id}", () => catalog.GetProductAsync(id, ct), warnings)).ToList();
        var reviewTasks = productIds.Select(id => SafeAsync($"reviews:{id}", () => reviews.GetForProductAsync(id, 3, ct), warnings)).ToList();

        var catalogResults = await Task.WhenAll(catalogTasks);
        var reviewResults = await Task.WhenAll(reviewTasks);

        var products = productIds.Zip(catalogResults).ToDictionary(x => x.First, x => x.Second);
        var ratings = productIds.Zip(reviewResults).ToDictionary(x => x.First, x => x.Second);

        var lines = order.Items.Select(i =>
        {
            var p = products[i.ProductId];
            var r = ratings[i.ProductId];
            return new OrderCardLineDto(
                i.ProductId, i.ProductName, i.Units, i.UnitPrice, i.UnitPrice * i.Units - i.Discount,
                p is null ? null : new CatalogInfoDto(p.Price, p.AvailableStock > 0, p.BrandName, p.Description,
                    p.Images?.FirstOrDefault(), p.Price != i.UnitPrice),
                r is null ? null : new RatingInfoDto(
                    r.Items.Count > 0 ? Math.Round(r.Items.Average(x => x.Rating), 2) : null,
                    r.TotalCount, r.Items.Select(x => x.Text).ToList()));
        }).ToList();

        span?.SetTag("aggregate.partial", warnings.Count > 0);
        logger.LogInformation("Order card {OrderId} aggregated: {LinesCount} lines, {WarningsCount} warnings",
            orderId, lines.Count, warnings.Count);
        return new OrderCardDto(order.Id, order.Status, order.OrderDate, order.TotalAmount, lines, warnings, warnings.Count > 0);
    }

    /// <summary>Логує кожен виклик downstream-сервісу з тривалістю.</summary>
    private async Task<T?> TimedAsync<T>(string source, Func<Task<T?>> call) where T : class
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await call();
            logger.LogInformation("Downstream call {Source} succeeded in {ElapsedMs:0.0} ms", source, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Downstream call {Source} failed after {ElapsedMs:0.0} ms: {Error}", source,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, ex.Message);
            throw;
        }
    }

    /// <summary>Часткова відмова: помилка допоміжного сервісу не валить відповідь (не 500), а додає попередження.</summary>
    private async Task<T?> SafeAsync<T>(string source, Func<Task<T?>> call, List<string> warnings) where T : class
    {
        try { return await TimedAsync(source, call); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException
                                       or Polly.CircuitBreaker.BrokenCircuitException or System.Text.Json.JsonException)
        {
            lock (warnings) warnings.Add($"{source} unavailable: {ex.GetType().Name}");
            return null;
        }
    }
}
