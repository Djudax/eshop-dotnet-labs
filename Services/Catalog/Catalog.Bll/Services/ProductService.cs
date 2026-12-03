using AutoMapper;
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
public sealed class ProductService(IUnitOfWork uow, IMapper mapper, ILogger<ProductService> logger) : IProductService
{
    /// <summary>Власне джерело spans бізнес-операцій каталогу ("Catalog.*" у ServiceDefaults).</summary>
    public static readonly System.Diagnostics.ActivitySource Activity = new("Catalog.Bll");

    public async Task<PagedResult<ProductDto>> GetListAsync(ProductQuery query, CancellationToken ct = default)
    {
        var total = await uow.Products.CountAsync(new ProductsFilterSpec(query, paged: false), ct);   // COUNT(*) у БД
        var items = await uow.Products.ListAsync(new ProductsFilterSpec(query), ct);                  // OFFSET/FETCH у БД
        return new PagedResult<ProductDto>(mapper.Map<List<ProductDto>>(items), total, query.SafePage, query.SafePageSize);
    }

    public async Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var product = await uow.Products.GetWithDetailsAsync(id, ct)                                 // eager loading
                      ?? throw new EntityNotFoundException(nameof(Product), id);
        return mapper.Map<ProductDetailsDto>(product);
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

        logger.LogInformation("Product {ProductId} created with SKU {Sku} at {Price}", product.Id, product.Sku, product.Price);
        return mapper.Map<ProductDto>(product);
    }

    public async Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        product.Rename(input.Name);
        product.ChangePrice(input.Price);
        await uow.SaveChangesAsync(ct);
    }

    public async Task<ProductDto> ChangePriceAsync(int id, decimal price, CancellationToken ct = default)
    {
        using var span = Activity.StartActivity("catalog.price.change");
        span?.SetTag("product.id", id);
        var product = await LoadAsync(id, ct);
        var old = product.Price;
        product.ChangePrice(price);
        await uow.SaveChangesAsync(ct);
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
        logger.LogInformation("Removed {Quantity} units of product {ProductId}, left {Stock}", quantity, id, product.AvailableStock);
        return mapper.Map<ProductDto>(product);
    }

    public async Task<ProductDto> AddStockAsync(int id, int quantity, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        product.AddStock(quantity);
        await uow.SaveChangesAsync(ct);
        return mapper.Map<ProductDto>(product);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var product = await LoadAsync(id, ct);
        uow.Products.Delete(product);
        await uow.SaveChangesAsync(ct);
        logger.LogInformation("Product {ProductId} deleted", id);
    }

    private async Task<Product> LoadAsync(int id, CancellationToken ct)
        => await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
}
