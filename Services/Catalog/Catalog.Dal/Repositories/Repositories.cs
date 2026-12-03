using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using Catalog.Dal.Interfaces;
using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Dal.Repositories;

public class GenericRepository<T>(CatalogDbContext context) : IGenericRepository<T> where T : class
{
    protected readonly CatalogDbContext Context = context;
    protected readonly DbSet<T> Set = context.Set<T>();

    public async Task<T?> GetByIdAsync(int id, CancellationToken ct = default)
        => await Set.FindAsync([id], ct);

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
        => await Set.AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(T entity, CancellationToken ct = default)
        => await Set.AddAsync(entity, ct);

    public void Update(T entity) => Set.Update(entity);       // лише стан у контексті — синхронно
    public void Delete(T entity) => Set.Remove(entity);

    // Специфікація → IQueryable (Where/OrderBy/Include/Skip/Take) → один SQL-запит.
    public async Task<IReadOnlyList<T>> ListAsync(ISpecification<T> spec, CancellationToken ct = default)
        => await Set.WithSpecification(spec).ToListAsync(ct);

    public async Task<IReadOnlyList<TResult>> ListAsync<TResult>(ISpecification<T, TResult> spec, CancellationToken ct = default)
        => await Set.WithSpecification(spec).ToListAsync(ct);

    // Для totalCount ігноруємо Skip/Take і сортування — рахує БД (SELECT COUNT).
    public Task<int> CountAsync(ISpecification<T> spec, CancellationToken ct = default)
        => SpecificationEvaluator.Default.GetQuery(Set.AsQueryable(), spec, evaluateCriteriaOnly: true).CountAsync(ct);

    public Task<T?> FirstOrDefaultAsync(ISpecification<T> spec, CancellationToken ct = default)
        => Set.WithSpecification(spec).FirstOrDefaultAsync(ct);
}

public class ProductRepository(CatalogDbContext context) : GenericRepository<Product>(context), IProductRepository
{
    // Eager Loading: Include/ThenInclude → один запит (AsSplitQuery не використовуємо навмисно).
    public Task<Product?> GetWithDetailsAsync(int id, CancellationToken ct = default)
        => Set.Include(p => p.Brand)
              .Include(p => p.Detail)
              .Include(p => p.Images.OrderBy(i => i.SortOrder))
              .Include(p => p.ProductCategories).ThenInclude(pc => pc.Category)
              .FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default)
        => Set.AnyAsync(p => p.Sku == sku, ct);
}

public class CategoryRepository(CatalogDbContext context) : GenericRepository<Category>(context), ICategoryRepository
{
    // Explicit Loading: 1-й запит — категорія, 2-й — її товари (лише коли справді потрібні).
    public async Task<Category?> GetWithProductsAsync(int id, CancellationToken ct = default)
    {
        var category = await Set.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null) return null;
        await Context.Entry(category)
            .Collection(c => c.ProductCategories)
            .Query()
            .Include(pc => pc.Product)
            .LoadAsync(ct);
        return category;
    }

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => Set.AnyAsync(c => c.Id == id, ct);
}

public class ProductCategoryRepository(CatalogDbContext context) : IProductCategoryRepository
{
    private readonly DbSet<ProductCategory> _set = context.ProductCategories;

    // LINQ to Entities по проміжній сутності M:N з фільтром за її власним полем AddedAt.
    public async Task<IReadOnlyList<Product>> GetRecentlyAddedAsync(string categoryName, DateTime since, CancellationToken ct = default)
        => await _set
            .Where(pc => pc.Category.Name == categoryName && pc.AddedAt >= since)
            .OrderByDescending(pc => pc.AddedAt)
            .Select(pc => pc.Product)
            .AsNoTracking()
            .ToListAsync(ct);

    // GROUP BY через проміжну таблицю — агрегати рахує SQL Server.
    public async Task<IReadOnlyList<(string Category, int Products, decimal AvgPrice)>> GetCategoryStatsAsync(CancellationToken ct = default)
    {
        var rows = await _set
            .GroupBy(pc => pc.Category.Name)
            .Select(g => new { g.Key, Count = g.Count(), Avg = g.Average(pc => pc.Product.Price) })
            .OrderBy(x => x.Key)
            .ToListAsync(ct);
        return rows.Select(r => (r.Key, r.Count, r.Avg)).ToList();
    }
}

public class BrandRepository(CatalogDbContext context) : GenericRepository<Brand>(context), IBrandRepository
{
    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => Set.AnyAsync(b => b.Id == id, ct);
}
