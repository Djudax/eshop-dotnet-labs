using System.ComponentModel.DataAnnotations;

namespace Catalog.Bll.Dto;

public record ProductDto(int Id, string Name, string Sku, decimal Price, int AvailableStock, int BrandId, string? BrandName);

public record ProductDetailsDto(
    int Id, string Name, string Sku, decimal Price, int AvailableStock,
    string? BrandName, string? Description, string? Manufacturer,
    IReadOnlyList<string> Images, IReadOnlyList<CategoryShortDto> Categories);

public record CategoryShortDto(int Id, string Name, DateTime AddedAt);

public record CategoryDto(int Id, string Name);

public record CategoryWithProductsDto(int Id, string Name, IReadOnlyList<ProductDto> Products);

public record CategoryStatsDto(string Category, int Products, decimal AveragePrice);

// DataAnnotations — прості «формальні» правила (обов'язковість, довжина, діапазон).
// Складні правила (формат SKU, існування бренду/категорій) — у FluentValidation-валідаторах.
public record CreateProductDto(
    [property: Required, StringLength(200)] string Name,
    [property: Required, StringLength(50)] string Sku,
    decimal Price,
    int BrandId,
    [property: StringLength(4000)] string? Description = null,
    string? Manufacturer = null,
    int InitialStock = 0,
    IReadOnlyList<int>? CategoryIds = null);

public record UpdateProductDto([property: Required, StringLength(200)] string Name, decimal Price);

public record ChangePriceDto(decimal Price);

public record StockChangeDto([property: Range(1, 100_000)] int Quantity);

/// <summary>Контракт запиту колекції: page з 1, pageSize за замовчуванням 20 (макс. 100), фільтри й сортування.</summary>
public record ProductQuery(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    int? BrandId = null,
    int? CategoryId = null,
    bool? InStock = null,
    string SortBy = "name",
    string SortDir = "asc")
{
    public const int MaxPageSize = 100;
    public int SafePage => Math.Max(1, Page);
    public int SafePageSize => Math.Clamp(PageSize, 1, MaxPageSize);
}

/// <summary>Контракт відповіді: items + метадані (також дублюються в заголовку X-Pagination).</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}
