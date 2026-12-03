using System.Data;
using Microsoft.Data.SqlClient;
using Orders.Domain.Exceptions;

namespace Orders.Dal.Repositories;

/// <summary>
/// Спільна база: репозиторій отримує НЕ рядок підключення, а з'єднання Unit of Work
/// і доступ до його поточної транзакції — тому всі репозиторії однієї операції
/// працюють в одній транзакції.
/// </summary>
public abstract class RepositoryBase(SqlConnection connection, Func<SqlTransaction?> currentTransaction)
{
    protected readonly SqlConnection Connection = connection;

    /// <summary>Поточна транзакція UoW (null, якщо не розпочата).</summary>
    protected SqlTransaction? Transaction => currentTransaction();

    protected async Task EnsureOpenAsync(CancellationToken ct)
    {
        if (Connection.State != ConnectionState.Open)
            await Connection.OpenAsync(ct);
    }

    /// <summary>Перетворює SqlException на доменні винятки (raw SQL-повідомлення не потрапляє в API).</summary>
    protected static async Task<T> TranslateAsync<T>(Func<Task<T>> action, string context)
    {
        try { return await action(); }
        catch (SqlException ex) when (ex.Number == 50001) { throw new NotFoundException(ex.Message); }
        catch (SqlException ex) when (ex.Number == 50002) { throw new BusinessConflictException(ex.Message); }
        catch (SqlException ex) when (ex.Number == 50003) { throw new ValidationException(ex.Message); }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        { throw new BusinessConflictException($"{context}: record with the same key already exists"); }
        catch (SqlException ex) when (ex.Number == 547)
        { throw new BusinessConflictException($"{context}: constraint violation"); }
    }

    protected static Task TranslateAsync(Func<Task> action, string context)
        => TranslateAsync(async () => { await action(); return true; }, context);
}
