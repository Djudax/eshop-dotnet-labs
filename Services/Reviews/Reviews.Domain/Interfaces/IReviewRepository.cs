using Reviews.Domain.Common;
using Reviews.Domain.Entities;

namespace Reviews.Domain.Interfaces;

/// <summary>Узагальнений контракт репозиторію агрегату (внутрішній шар; реалізація — Reviews.Infrastructure).</summary>
public interface IRepository<T> where T : BaseEntity
{
    Task<T?> GetByIdAsync(string id, CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);

    /// <summary>Оновлення з оптимістичною конкурентністю: пише лише якщо version у БД = expectedVersion, інакше ConcurrencyException.</summary>
    Task UpdateAsync(T entity, int expectedVersion, CancellationToken ct = default);

    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}

/// <summary>Репозиторій агрегату Review (write-сторона CQRS).</summary>
public interface IReviewRepository : IRepository<Review>
{
    Task<bool> ExistsAsync(long productId, string authorUserId, CancellationToken ct = default);
}
