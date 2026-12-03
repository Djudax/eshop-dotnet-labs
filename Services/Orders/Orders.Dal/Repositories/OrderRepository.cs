using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Orders.Dal.Interfaces;
using Orders.Domain;

namespace Orders.Dal.Repositories;

/// <summary>Dapper-репозиторій замовлень: multi-mapping і виклики процедур з Лаб. 01.</summary>
public sealed class OrderRepository(SqlConnection connection, Func<SqlTransaction?> tx)
    : BaseDapperRepository<Order>(connection, tx, "dbo.Orders"), IOrderRepository
{
    public override Task<long> AddAsync(Order order, CancellationToken ct = default) => TranslateAsync(() =>
        Connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "INSERT dbo.Orders (CustomerId, Status) OUTPUT INSERTED.Id VALUES (@CustomerId, @Status)",
            new { order.CustomerId, order.Status }, Transaction, cancellationToken: ct)), "Order");

    public Task AddDetailsAsync(OrderDetails d, CancellationToken ct = default) => TranslateAsync(() =>
        Connection.ExecuteAsync(new CommandDefinition(
            @"INSERT dbo.OrderDetails (OrderId, ShippingAddress, City, PostalCode, Comment)
              VALUES (@OrderId, @ShippingAddress, @City, @PostalCode, @Comment)", d, Transaction, cancellationToken: ct)), "OrderDetails");

    public Task AddItemAsync(OrderItem i, CancellationToken ct = default) => TranslateAsync(() =>
        Connection.ExecuteAsync(new CommandDefinition(
            @"INSERT dbo.OrderItems (OrderId, ProductId, ProductName, UnitPrice, Discount, Units)
              VALUES (@OrderId, @ProductId, @ProductName, @UnitPrice, @Discount, @Units)", i, Transaction, cancellationToken: ct)), "OrderItem");

    public Task RecalculateTotalAsync(long orderId, CancellationToken ct = default)
        => Connection.ExecuteAsync(new CommandDefinition(
            @"UPDATE dbo.Orders SET TotalAmount = ISNULL((SELECT SUM((UnitPrice - Discount) * Units)
                FROM dbo.OrderItems WHERE OrderId = @OrderId), 0), UpdatedAt = SYSUTCDATETIME()
              WHERE Id = @OrderId", new { OrderId = orderId }, Transaction, cancellationToken: ct));

    /// <summary>Замовлення з позиціями одним запитом (multi-mapping, splitOn).</summary>
    public async Task<Order?> GetWithItemsAsync(long orderId, CancellationToken ct = default)
    {
        const string sql = @"
            SELECT o.Id, o.CustomerId, o.Status, o.OrderDate, o.TotalAmount, o.RowVersion,
                   i.OrderId, i.ProductId, i.ProductName, i.UnitPrice, i.Discount, i.Units
            FROM dbo.Orders o LEFT JOIN dbo.OrderItems i ON i.OrderId = o.Id
            WHERE o.Id = @OrderId AND o.IsDeleted = 0";
        Order? result = null;
        await Connection.QueryAsync<Order, OrderItem?, Order>(
            new CommandDefinition(sql, new { OrderId = orderId }, Transaction, cancellationToken: ct),
            (order, item) =>
            {
                result ??= order;
                if (item is not null) result.Items.Add(item);
                return result;
            },
            splitOn: "OrderId");
        return result;
    }

    public async Task<IReadOnlyList<Order>> GetByCustomerAsync(long customerId, string? status, CancellationToken ct = default)
        => (await Connection.QueryAsync<Order>(new CommandDefinition(
            @"SELECT Id, CustomerId, Status, OrderDate, TotalAmount, RowVersion FROM dbo.Orders
              WHERE CustomerId = @CustomerId AND (@Status IS NULL OR Status = @Status) AND IsDeleted = 0
              ORDER BY OrderDate DESC",                                    // IX_Orders_CustomerId_Status
            new { CustomerId = customerId, Status = status }, Transaction, cancellationToken: ct))).AsList();

    public Task ConfirmAsync(long orderId, CancellationToken ct = default) => TranslateAsync(() =>
        Connection.ExecuteAsync(new CommandDefinition("dbo.usp_ChangeOrderStatus",
            new { OrderId = orderId, NewStatus = OrderStatus.StockConfirmed }, Transaction,
            commandType: CommandType.StoredProcedure, cancellationToken: ct)), "Order");

    public Task ChangeStatusAsync(long orderId, string newStatus, CancellationToken ct = default) => TranslateAsync(() =>
        Connection.ExecuteAsync(new CommandDefinition("dbo.usp_ChangeOrderStatus",
            new { OrderId = orderId, NewStatus = newStatus }, Transaction,
            commandType: CommandType.StoredProcedure, cancellationToken: ct)), "Order");
}
