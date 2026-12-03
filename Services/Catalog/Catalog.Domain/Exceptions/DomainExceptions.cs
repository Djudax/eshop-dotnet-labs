namespace Catalog.Domain.Exceptions;

/// <summary>Порушення інваріанта сутності (ціна ≤ 0, недостатній залишок) → 409.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>Ресурс не знайдено → 404.</summary>
public sealed class EntityNotFoundException(string entity, object key)
    : Exception($"{entity} with id '{key}' was not found");

/// <summary>Конфлікт з даними в БД (дубль SKU, гонка оновлень) → 409.</summary>
public sealed class ConflictException(string message) : Exception(message);

/// <summary>Бізнес-валідація на рівні сервісу → 400.</summary>
public sealed class ValidationException(IDictionary<string, string[]> errors)
    : Exception("One or more validation errors occurred")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}
