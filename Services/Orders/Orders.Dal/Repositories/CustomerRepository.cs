using System.Data;
using Microsoft.Data.SqlClient;
using Orders.Dal.Interfaces;
using Orders.Domain;

namespace Orders.Dal.Repositories;

/// <summary>
/// Репозиторій на ЧИСТОМУ ADO.NET: SqlCommand + параметри + ручне читання SqlDataReader.
/// Свідомо не успадковує IGenericRepository/BaseDapperRepository — демонструє роботу
/// з підключенням, параметризацією й транзакцією без сторонніх бібліотек.
/// </summary>
public sealed class CustomerRepository(SqlConnection connection, Func<SqlTransaction?> tx)
    : RepositoryBase(connection, tx), ICustomerRepository
{
    private const string SelectColumns = "SELECT Id, Email, FullName, Phone, CreatedAt, IsDeleted FROM dbo.Customers";

    public async Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var command = new SqlCommand($"{SelectColumns} WHERE Id = @Id AND IsDeleted = 0", Connection, Transaction);
        command.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;           // лише параметр
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var command = new SqlCommand($"{SelectColumns} WHERE IsDeleted = 0 ORDER BY Id", Connection, Transaction);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<Customer>();
        while (await reader.ReadAsync(ct)) result.Add(Map(reader));
        return result;
    }

    public async Task<bool> ExistsByEmailAsync(string email, CancellationToken ct = default)
    {
        await EnsureOpenAsync(ct);
        await using var command = new SqlCommand(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Customers WHERE Email = @Email) THEN 1 ELSE 0 END",
            Connection, Transaction);
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = email;
        return (int)(await command.ExecuteScalarAsync(ct))! == 1;
    }

    public Task<long> AddAsync(Customer customer, CancellationToken ct = default) => TranslateAsync(async () =>
    {
        await EnsureOpenAsync(ct);
        await using var command = new SqlCommand(
            "INSERT dbo.Customers (Email, FullName, Phone) OUTPUT INSERTED.Id VALUES (@Email, @FullName, @Phone)",
            Connection, Transaction);
        command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = customer.Email;
        command.Parameters.Add("@FullName", SqlDbType.NVarChar, 200).Value = customer.FullName;   // O'Brien — безпечно
        command.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = (object?)customer.Phone ?? DBNull.Value;
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }, "Customer");

    private static Customer Map(SqlDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Email = r.GetString(1),
        FullName = r.GetString(2),
        Phone = r.IsDBNull(3) ? null : r.GetString(3),
        CreatedAt = r.GetDateTime(4),
        IsDeleted = r.GetBoolean(5)
    };
}
