using Ardalis.Specification;
using Catalog.Domain.Entities;

namespace Catalog.Dal.Interfaces;

/// <summary>Async Generic Repository — той самий контракт, що в Лаб. 02, але на DbSet&lt;T&gt;.</summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    void Update(T entity);
    void Delete(T entity);

    // Specification pattern: репозиторій лише інтерпретує специфікацію.
    Task<IReadOnlyList<T>> ListAsync(ISpecification<T> spec, CancellationToken ct = default);
    Task<IReadOnlyList<TResult>> ListAsync<TResult>(ISpecification<T, TResult> spec, CancellationToken ct = default);
    Task<int> CountAsync(ISpecification<T> spec, CancellationToken ct = default);
    Task<T?> FirstOrDefaultAsync(ISpecification<T> spec, CancellationToken ct = default);
}

/// <summary>Eager Loading — картка товару з усім пов'язаним одним запитом.</summary>
public interface IProductRepository : IGenericRepository<Product>
{
    Task<Product?> GetWithDetailsAsync(int id, CancellationToken ct = default);
    Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default);
}

/// <summary>Explicit Loading — товари категорії довантажуються окремим запитом.</summary>
public interface ICategoryRepository : IGenericRepository<Category>
{
    Task<Category?> GetWithProductsAsync(int id, CancellationToken ct = default);
    Task<bool> ExistsAsync(int id, CancellationToken ct = default);
}

/// <summary>LINQ to Entities — вибірка M:N через проміжну сутність та її поле AddedAt.</summary>
public interface IProductCategoryRepository
{
    Task<IReadOnlyList<Product>> GetRecentlyAddedAsync(string categoryName, DateTime since, CancellationToken ct = default);
    Task<IReadOnlyList<(string Category, int Products, decimal AvgPrice)>> GetCategoryStatsAsync(CancellationToken ct = default);
}

public interface IBrandRepository : IGenericRepository<Brand>
{
    Task<bool> ExistsAsync(int id, CancellationToken ct = default);
}

/// <summary>Unit of Work: репозиторії лише змінюють контекст, SaveChangesAsync — один раз у кінці операції.</summary>
public interface IUnitOfWork
{
    IProductRepository Products { get; }
    ICategoryRepository Categories { get; }
    IProductCategoryRepository ProductCategories { get; }
    IBrandRepository Brands { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
