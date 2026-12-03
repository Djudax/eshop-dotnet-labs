using AutoMapper;
using Catalog.Bll.Dto;
using Catalog.Dal.Interfaces;
using Catalog.Domain.Entities;
using Catalog.Domain.Exceptions;

namespace Catalog.Bll.Services;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct = default);
    Task<CategoryWithProductsDto> GetWithProductsAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<ProductDto>> GetRecentlyAddedAsync(string categoryName, int days, CancellationToken ct = default);
    Task<IReadOnlyList<CategoryStatsDto>> GetStatsAsync(CancellationToken ct = default);
}

public sealed class CategoryService(IUnitOfWork uow, IMapper mapper, Caching.ITwoLevelCache cache) : ICategoryService
{
    /// <summary>Довідник категорій змінюється рідко → cache-aside з довшим TTL (ключ catalog:categories:all).</summary>
    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct = default)
        => await cache.GetOrCreateAsync(Caching.CacheKeys.Categories, Caching.CacheKeys.Reference,
            async token => mapper.Map<List<CategoryDto>>(await uow.Categories.GetAllAsync(token)), ct);

    public async Task<CategoryWithProductsDto> GetWithProductsAsync(int id, CancellationToken ct = default)
    {
        var category = await uow.Categories.GetWithProductsAsync(id, ct)          // explicit loading (2 запити)
                       ?? throw new EntityNotFoundException(nameof(Category), id);
        return mapper.Map<CategoryWithProductsDto>(category);
    }

    public async Task<IReadOnlyList<ProductDto>> GetRecentlyAddedAsync(string categoryName, int days, CancellationToken ct = default)
    {
        if (days is < 1 or > 365)
            throw new ValidationException(new Dictionary<string, string[]> { ["days"] = ["days must be between 1 and 365"] });
        var since = DateTime.UtcNow.AddDays(-days);
        return mapper.Map<List<ProductDto>>(await uow.ProductCategories.GetRecentlyAddedAsync(categoryName, since, ct));
    }

    public async Task<IReadOnlyList<CategoryStatsDto>> GetStatsAsync(CancellationToken ct = default)
        => (await uow.ProductCategories.GetCategoryStatsAsync(ct))
            .Select(s => new CategoryStatsDto(s.Category, s.Products, Math.Round(s.AvgPrice, 2)))
            .ToList();
}
