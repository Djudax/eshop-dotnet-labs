using System.Data;
using Orders.Domain;

namespace Orders.Dal.Interfaces;

/// <summary>Спільний CRUD-контракт. Методи повертають моделі, а не DataReader/DataTable.</summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task<long> AddAsync(T entity, CancellationToken ct = default);
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);   // soft delete
}

/// <summary>Замовлення (Dapper): multi-mapping, виклики процедур.</summary>
public interface IOrderRepository : IGenericRepository<Order>
{
    Task<Order?> GetWithItemsAsync(long orderId, CancellationToken ct = default);
    Task<IReadOnlyList<Order>> GetByCustomerAsync(long customerId, string? status, CancellationToken ct = default);
    Task AddDetailsAsync(OrderDetails details, CancellationToken ct = default);
    Task AddItemAsync(OrderItem item, CancellationToken ct = default);
    Task RecalculateTotalAsync(long orderId, CancellationToken ct = default);
    Task ConfirmAsync(long orderId, CancellationToken ct = default);                          // usp_ConfirmOrder
    Task ChangeStatusAsync(long orderId, string newStatus, CancellationToken ct = default);   // usp_ChangeOrderStatus
}

/// <summary>Товари (Dapper).</summary>
public interface IProductRepository : IGenericRepository<Product>
{
    Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default);
    Task DecreaseStockAsync(long productId, int quantity, CancellationToken ct = default);
}

/// <summary>Покупці — чистий ADO.NET; свідомо НЕ успадковує IGenericRepository.</summary>
public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default);
    Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default);
    Task<long> AddAsync(Customer customer, CancellationToken ct = default);
}

/// <summary>Одне з'єднання й одна транзакція на бізнес-операцію (Scoped = на HTTP-запит).</summary>
public interface IUnitOfWork : IAsyncDisposable
{
    ICustomerRepository Customers { get; }
    IOrderRepository Orders { get; }
    IProductRepository Products { get; }
    Task BeginTransactionAsync(IsolationLevel level = IsolationLevel.ReadCommitted, CancellationToken ct = default);
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
