using Dapper;
using Microsoft.Data.SqlClient;
using Orders.Dal.Interfaces;

namespace Orders.Dal.Repositories;

/// <summary>
/// Спільний CRUD на Dapper, написаний один раз. Ім'я таблиці — константа з коду
/// конкретного репозиторію (не вхідні дані), тому його підстановка в текст запиту безпечна;
/// усі значення передаються лише параметрами.
/// </summary>
public abstract class BaseDapperRepository<T>(SqlConnection connection, Func<SqlTransaction?> tx, string tableName)
    : RepositoryBase(connection, tx), IGenericRepository<T> where T : class
{
    protected readonly string TableName = tableName;

    public virtual async Task<T?> GetByIdAsync(long id, CancellationToken ct = default)
        => await Connection.QuerySingleOrDefaultAsync<T>(new CommandDefinition(
            $"SELECT * FROM {TableName} WHERE Id = @Id AND IsDeleted = 0", new { Id = id }, Transaction, cancellationToken: ct));

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default)
        => (await Connection.QueryAsync<T>(new CommandDefinition(
            $"SELECT * FROM {TableName} WHERE IsDeleted = 0 ORDER BY Id", transaction: Transaction, cancellationToken: ct))).AsList();

    public abstract Task<long> AddAsync(T entity, CancellationToken ct = default);

    public virtual async Task<bool> DeleteAsync(long id, CancellationToken ct = default)
        => await Connection.ExecuteAsync(new CommandDefinition(
            $"UPDATE {TableName} SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0",
            new { Id = id }, Transaction, cancellationToken: ct)) > 0;
}
