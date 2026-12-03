using System.Data;
using Microsoft.Data.SqlClient;
using Orders.Dal.Interfaces;
using Orders.Dal.Repositories;

namespace Orders.Dal;

/// <summary>
/// Unit of Work на ADO.NET: ОДНЕ з'єднання на HTTP-запит (Scoped) і одна транзакція,
/// спільна для всіх репозиторіїв. Пул підключень SqlClient увімкнено за замовчуванням,
/// тому відкриття/закриття з'єднання на запит дешеве.
///
/// Рівень ізоляції за замовчуванням — ReadCommitted: компроміс між узгодженістю й
/// блокуваннями. Вищі рівні (RepeatableRead/Serializable) прибирають аномалії читання,
/// але тримають більше блокувань і підвищують ризик deadlock. Критичні рядки ми
/// блокуємо точково (UPDLOCK у процедурах, умовний UPDATE залишку).
/// Таймаут команди — 30 с (Command Timeout у рядку підключення).
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly SqlConnection _connection;
    private SqlTransaction? _transaction;

    public UnitOfWork(string connectionString)
    {
        _connection = new SqlConnection(connectionString);
        Customers = new CustomerRepository(_connection, () => _transaction);
        Orders = new OrderRepository(_connection, () => _transaction);
        Products = new ProductRepository(_connection, () => _transaction);
    }

    public ICustomerRepository Customers { get; }
    public IOrderRepository Orders { get; }
    public IProductRepository Products { get; }

    public async Task BeginTransactionAsync(IsolationLevel level = IsolationLevel.ReadCommitted, CancellationToken ct = default)
    {
        if (_transaction is not null) throw new InvalidOperationException("Transaction already started");
        if (_connection.State != ConnectionState.Open) await _connection.OpenAsync(ct);
        _transaction = (SqlTransaction)await _connection.BeginTransactionAsync(level, ct);
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        if (_transaction is null) throw new InvalidOperationException("No active transaction");
        await _transaction.CommitAsync(ct);
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    public async Task RollbackAsync(CancellationToken ct = default)
    {
        if (_transaction is null) return;
        await _transaction.RollbackAsync(ct);
        await _transaction.DisposeAsync();
        _transaction = null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_transaction is not null) await _transaction.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
