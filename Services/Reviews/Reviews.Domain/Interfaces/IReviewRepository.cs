using Reviews.Domain.Entities;

namespace Reviews.Domain.Interfaces;

/// <summary>
/// Репозиторій агрегату — контракт у внутрішньому шарі (Dependency Inversion);
/// реалізація на MongoDB.Driver — у Reviews.Infrastructure.
/// </summary>
public interface IReviewRepository
{
    Task<Review?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<bool> ExistsAsync(long productId, string authorUserId, CancellationToken ct = default);
    Task AddAsync(Review review, CancellationToken ct = default);

    /// <summary>Оновлення з оптимістичною конкурентністю: пише лише якщо version у БД = expectedVersion.</summary>
    Task UpdateAsync(Review review, int expectedVersion, CancellationToken ct = default);

    Task<bool> DeleteAsync(string id, CancellationToken ct = default);
}
