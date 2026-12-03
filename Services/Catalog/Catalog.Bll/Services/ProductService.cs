using AutoMapper;
using Catalog.Bll.Caching;
using Catalog.Bll.Dto;
using Catalog.Bll.Specifications;
using Catalog.Dal.Interfaces;
using Catalog.Domain.Entities;
using Catalog.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Catalog.Bll.Services;

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetListAsync(ProductQuery query, CancellationToken ct = default);
    Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int threshold, CancellationToken ct = default);
    Task<IReadOnlyList<ProductDto>> GetByBrandAsync(int brandId, CancellationToken ct = default);
    Task<ProductDto> CreateAsync(CreateProductDto input, CancellationToken ct = default);
    Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct = default);
    Task<ProductDto> ChangePriceAsync(int id, decimal price, CancellationToken ct = default);
    Task<ProductDto> RemoveStockAsync(int id, int quantity, CancellationToken ct = default);
    Task<ProductDto> AddStockAsync(int id, int quantity, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
}

/// <summary>
/// Бізнес-операції каталогу. Працює лише через Unit of Work (без прямого DbContext).
/// Інваріанти сутності (ціна &gt; 0, залишок) перевіряє Product; сервіс — правила, що потребують даних з БД.
/// </summary>
public sealed class ProductService(IUnitOfWork uow, IMapper mapper, ITwoLevelCache cache, ILogger<ProductService> logger) : IProductService
{
    /// <summary>Власне джерело spans бізнес-операцій каталогу ("Catalog.*" у ServiceDefaults).</summary>
    public static readonly System.Diagnostics.ActivitySource Activity = new("Catalog.Bll");

    /// <summary>Read-heavy: сторінка каталогу через cache-aside (L1 → L2 → БД); ключ = покоління списків + параметри запиту.</summary>
    public async Task<PagedResult<ProductDto>> GetListAsync(ProductQuery query, CancellationToken ct = default)
    {
        var generation = await cache.GetListGenerationAsync(ct);
        var key = CacheKeys.ProductList(generation,
            $"p{query.SafePage}:s{query.SafePageSize}:q{query.Search}:min{query.MinPrice}:max{query.MaxPrice}:b{query.BrandId}:c{query.CategoryId}:st{query.InStock}:{query.SortBy}:{query.SortDir}".ToLowerInvariant());

        return await cache.GetOrCreateAsync(key, CacheKeys.ProductPage, async token =>
        {
            var total = await uow.Products.CountAsync(new ProductsFilterSpec(query, paged: false), token);   // COUNT(*) у БД
            var items = await uow.Products.ListAsync(new ProductsFilterSpec(query), token);                  // OFFSET/FETCH у БД
            return new PagedResult<ProductDto>(mapper.Map<List<ProductDto>>(items), total, query.SafePage, query.SafePageSize);
        }, ct);
    }

    /// <summary>Картка товару: cache-aside з ключем catalog:product:{id}.</summary>
    public async Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct = default)
        => await cache.GetOrCreateAsync(CacheKeys.Product(id), CacheKeys.ProductCard, async token =>
        {
            var product = await uow.Products.GetWithDetailsAsync(id, token)                              // eager loading
                          ?? throw new EntityNotFoundException(nameof(Product), id);
            return mapper.Map<ProductDetailsDto>(product);
        }, ct);

    /// <summary>Інвалідація одразу після успішного запису: картка + усі сторінки списку.</summary>
    private async Task InvalidateAsync(int? productId, string reason, CancellationToken ct)
    {
        if (productId is not null) await cache.RemoveAsync(CacheKeys.Product(productId.Value), reason, ct);
        await cache.InvalidateListsAsync(reason, ct);
    }

    public async Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int threshold, CancellationToken ct = default)
        => mapper.Map<List<ProductDto>>(await uow.Products.ListAsync(new LowStockProductsSpec(threshold), ct));

    public async Task<IReadOnlyList<ProductDto>> GetByBrandAsync(int brandId, CancellationToken ct = default)
    {
        if (!await uow.Brands.ExistsAsync(brandId, ct)) throw new EntityNotFoundException(nameof(Brand), brandId);
        return await uow.Products.ListAsync(new ProductsByBrandSpec(brandId), ct);
    }

    public async Task<ProductDto> CreateAsync(CreateProductDto input, CancellationToken ct = default)
    {
        using var span = Activity.StartActivity("catalog.product.create");
        span?.SetTag("product.sku", input.Sku);
        var sku = input.Sku.Trim().ToUpperInvariant();
        if (await uow.Products.ExistsBySkuAsync(sku, ct))
            throw new ConflictException($"Product with SKU '{sku}' already exists");

        var errors = new Dictionary<string, string[]>();
        if (!await uow.Brands.ExistsAsync(input.BrandId, ct))
            errors[nameof(input.BrandId)] = [$"Brand {input.BrandId} does not exist"];
        foreach (var categoryId in input.CategoryIds ?? [])
            if (!await uow.Categories.ExistsAsync(categoryId, ct))
                errors[nameof(input.CategoryIds)] = [$"Category {categoryId} does not exist"];
        if (errors.Count > 0) throw new ValidationException(errors);

        var product = new Product(input.Name, sku, input.Price, input.BrandId);
        if (input.InitialStock > 0) product.AddStock(input.InitialStock);
        if (!string.IsNullOrWhiteSpace(input.Description)) product.SetDetail(input.Description, input.Manufacturer);
        foreach (var categoryId in input.CategoryIds ?? []) product.AssignCategory(categoryId);

        await uow.Products.AddAsync(product, ct);
        await uow.SaveChangesAsync(ct);                                  // один раз наприкінці операції
        await InvalidateAsync(null, $"product {product.Id} created", ct);

        logger.LogInformation("Product {ProductId} created with SKU {Sku} at {Price}", product.Id, product.Sku, product.Price);
        return mapper.Map<ProductDto>(product);
    }

    public async Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        product.Rename(input.Name);
        product.ChangePrice(input.Price);
        await uow.SaveChangesAsync(ct);
        await InvalidateAsync(id, "product updated", ct);
    }

    public async Task<ProductDto> ChangePriceAsync(int id, decimal price, CancellationToken ct = default)
    {
        using var span = Activity.StartActivity("catalog.price.change");
        span?.SetTag("product.id", id);
        var product = await LoadAsync(id, ct);
        var old = product.Price;
        product.ChangePrice(price);
        await uow.SaveChangesAsync(ct);
        await InvalidateAsync(id, $"price changed {old} -> {price}", ct);
        logger.LogInformation("Product {ProductId} price changed {OldPrice} -> {NewPrice}", id, old, price);
        return mapper.Map<ProductDto>(product);
    }

    public async Task<ProductDto> RemoveStockAsync(int id, int quantity, CancellationToken ct = default)
    {
        using var span = Activity.StartActivity("catalog.stock.remove");
        span?.SetTag("product.id", id);
        span?.SetTag("stock.quantity", quantity);
        var product = await LoadAsync(id, ct);
        product.RemoveStock(quantity);                                   // DomainException → 409
        await uow.SaveChangesAsync(ct);                                  // RowVersion захищає від гонки
        await InvalidateAsync(id, $"stock removed: {quantity}", ct);
        logger.LogInformation("Removed {Quantity} units of product {ProductId}, left {Stock}", quantity, id, product.AvailableStock);
        return mapper.Map<ProductDto>(product);
    }

    public async Task<ProductDto> AddStockAsync(int id, int quantity, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        product.AddStock(quantity);
        await uow.SaveChangesAsync(ct);
        await InvalidateAsync(id, $"stock added: {quantity}", ct);
        return mapper.Map<ProductDto>(product);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        uow.Products.Delete(product);
        await uow.SaveChangesAsync(ct);
        await InvalidateAsync(id, "product deleted", ct);
        logger.LogInformation("Product {ProductId} deleted", id);
    }

    private async Task<Product> LoadAsync(int id, CancellationToken ct)
        => await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
}
