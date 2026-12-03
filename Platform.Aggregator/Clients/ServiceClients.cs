using System.Net;
using System.Net.Http.Json;

namespace Platform.Aggregator.Clients;

// Мінімальні контракти лише з потрібними агрегатору полями (без посилань на проєкти сервісів).
public record OrderItemResponse(long ProductId, string ProductName, decimal UnitPrice, decimal Discount, int Units);
public record OrderResponse(long Id, long CustomerId, string Status, DateTime OrderDate, decimal TotalAmount, List<OrderItemResponse> Items);
public record CatalogProductResponse(int Id, string Name, string Sku, decimal Price, int AvailableStock, string? BrandName,
    string? Description, List<string>? Images);
public record ReviewResponse(string Id, long ProductId, int Rating, string Text);
public record ReviewsPageResponse(List<ReviewResponse> Items, long TotalCount);

/// <summary>Typed HttpClient сервісу Замовлень; BaseAddress = логічне ім'я Aspire (service discovery).</summary>
public sealed class OrdersClient(HttpClient http)
{
    public async Task<OrderResponse?> GetOrderAsync(long id, CancellationToken ct)
    {
        using var response = await http.GetAsync($"/api/orders/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OrderResponse>(ct);
    }
}

public sealed class CatalogClient(HttpClient http)
{
    public async Task<CatalogProductResponse?> GetProductAsync(long id, CancellationToken ct)
    {
        using var response = await http.GetAsync($"/api/products/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<CatalogProductResponse>(ct);
    }
}

public sealed class ReviewsClient(HttpClient http)
{
    public async Task<ReviewsPageResponse> GetForProductAsync(long productId, int take, CancellationToken ct)
        => await http.GetFromJsonAsync<ReviewsPageResponse>($"/api/reviews?productId={productId}&pageSize={take}&sortBy=createdAt&sortDir=desc", ct)
           ?? new ReviewsPageResponse([], 0);
}
