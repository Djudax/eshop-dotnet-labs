using Catalog.Dal.Interfaces;
using Catalog.Dal.Repositories;
using Catalog.Domain.Exceptions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Dal;

/// <summary>
/// Усі репозиторії ділять один CatalogDbContext; SaveChangesAsync викликається один раз наприкінці
/// бізнес-операції — EF Core зберігає всі зміни в одній транзакції.
/// Технічні помилки БД перекладаються в доменні винятки (409).
/// </summary>
public sealed class UnitOfWork(CatalogDbContext context) : IUnitOfWork
{
    public IProductRepository Products { get; } = new ProductRepository(context);
    public ICategoryRepository Categories { get; } = new CategoryRepository(context);
    public IProductCategoryRepository ProductCategories { get; } = new ProductCategoryRepository(context);
    public IBrandRepository Brands { get; } = new BrandRepository(context);

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("The record was modified by another request. Reload and retry.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new ConflictException("A record with the same unique key already exists");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 547 })
        {
            throw new ConflictException("The operation violates a database constraint");
        }
    }
}
