namespace Orders.Domain.Exceptions;

/// <summary>Базовий доменний виняток.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>Ресурс не знайдено → HTTP 404 (THROW 50001 у процедурах).</summary>
public sealed class NotFoundException(string message) : DomainException(message);

/// <summary>Порушення бізнес-правила / недопустимий перехід → HTTP 409 (THROW 50002, UNIQUE 2601/2627).</summary>
public sealed class BusinessConflictException(string message) : DomainException(message);

/// <summary>Помилка бізнес-валідації → HTTP 400 (THROW 50003).</summary>
public sealed class ValidationException(string message, IDictionary<string, string[]>? errors = null)
    : DomainException(message)
{
    public IDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();
}
