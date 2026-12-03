using Dapper;
using Microsoft.Data.SqlClient;
using Orders.Dal.Interfaces;
using Orders.Domain;
using Orders.Domain.Exceptions;

namespace Orders.Dal.Repositories;

/// <summary>Dapper-репозиторій локальної копії товарів.</summary>
public sealed class ProductRepository(SqlConnection connection, Func<SqlTransaction?> tx)
    : BaseDapperRepository<Product>(connection, tx, "dbo.Products"), IProductRepository
{
    public override Task<long> AddAsync(Product p, CancellationToken ct = default) => TranslateAsync(async () =>
    {
        await Connection.ExecuteAsync(new CommandDefinition(
            "INSERT dbo.Products (Id, Sku, Name, Price, Stock) VALUES (@Id, @Sku, @Name, @Price, @Stock)",
            p, Transaction, cancellationToken: ct));
        return p.Id;
    }, "Product");

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default)
        => (await Connection.QueryAsync<Product>(new CommandDefinition(
            "SELECT Id, Sku, Name, Price, Stock, IsDeleted FROM dbo.Products WHERE Id IN @Ids AND IsDeleted = 0",
            new { Ids = ids.ToArray() }, Transaction, cancellationToken: ct))).AsList();   // Dapper розгортає IN у параметри

    /// <summary>Атомарне списання: умова Stock >= @Qty у самому UPDATE — без гонок.</summary>
    public async Task DecreaseStockAsync(long productId, int quantity, CancellationToken ct = default)
    {
        var affected = await Connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE dbo.Products SET Stock = Stock - @Qty, UpdatedAt = SYSUTCDATETIME()
              WHERE Id = @Id AND IsDeleted = 0 AND Stock >= @Qty",
            new { Id = productId, Qty = quantity }, Transaction, cancellationToken: ct));
        if (affected == 0)
            throw new BusinessConflictException($"Not enough stock for product {productId}");
    }
}
