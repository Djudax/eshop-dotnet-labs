using Ardalis.Specification;
using Catalog.Bll.Dto;
using Catalog.Domain.Entities;

namespace Catalog.Bll.Specifications;

/// <summary>
/// Фільтр + сортування + пагінація каталогу. Не залежить від EF — репозиторій лише застосовує
/// її через WithSpecification(), тому Where/OrderBy/OFFSET-FETCH виконуються в SQL.
/// </summary>
public sealed class ProductsFilterSpec : Specification<Product>
{
    public ProductsFilterSpec(ProductQuery q, bool paged = true)
    {
        Query.AsNoTracking().Include(p => p.Brand);

        if (!string.IsNullOrWhiteSpace(q.Search))
            Query.Where(p => p.Name.Contains(q.Search) || p.Sku.Contains(q.Search));
        if (q.MinPrice is not null) Query.Where(p => p.Price >= q.MinPrice);
        if (q.MaxPrice is not null) Query.Where(p => p.Price <= q.MaxPrice);
        if (q.BrandId is not null) Query.Where(p => p.BrandId == q.BrandId);
        if (q.CategoryId is not null) Query.Where(p => p.ProductCategories.Any(pc => pc.CategoryId == q.CategoryId));
        if (q.InStock == true) Query.Where(p => p.AvailableStock > 0);

        var desc = q.SortDir == "desc";
        switch (q.SortBy.ToLowerInvariant())                     // лише дозволені поля (whitelist)
        {
            case "price":   if (desc) Query.OrderByDescending(p => p.Price).ThenBy(p => p.Id); else Query.OrderBy(p => p.Price).ThenBy(p => p.Id); break;
            case "stock":   if (desc) Query.OrderByDescending(p => p.AvailableStock).ThenBy(p => p.Id); else Query.OrderBy(p => p.AvailableStock).ThenBy(p => p.Id); break;
            case "created": if (desc) Query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id); else Query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id); break;
            default:        if (desc) Query.OrderByDescending(p => p.Name).ThenBy(p => p.Id); else Query.OrderBy(p => p.Name).ThenBy(p => p.Id); break;
        }

        if (paged)
            Query.Skip((q.SafePage - 1) * q.SafePageSize).Take(q.SafePageSize);
    }
}

/// <summary>Друга специфікація з іншими критеріями — працює через той самий WithSpecification() без змін у репозиторії.</summary>
public sealed class LowStockProductsSpec : Specification<Product>
{
    public LowStockProductsSpec(int threshold)
    {
        Query.AsNoTracking()
             .Include(p => p.Brand)
             .Where(p => p.AvailableStock <= threshold)
             .OrderBy(p => p.AvailableStock)
             .ThenBy(p => p.Name);
    }
}

/// <summary>Специфікація з проєкцією: товари бренду одразу у DTO (SELECT лише потрібних колонок).</summary>
public sealed class ProductsByBrandSpec : Specification<Product, ProductDto>
{
    public ProductsByBrandSpec(int brandId)
    {
        Query.AsNoTracking().Where(p => p.BrandId == brandId).OrderBy(p => p.Name);
        Query.Select(p => new ProductDto(p.Id, p.Name, p.Sku, p.Price, p.AvailableStock, p.BrandId, p.Brand!.Name));
    }
}

public sealed class ProductBySkuSpec : SingleResultSpecification<Product>
{
    public ProductBySkuSpec(string sku) => Query.Where(p => p.Sku == sku);
}
