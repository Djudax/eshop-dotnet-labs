namespace Reviews.Domain.Exceptions;

/// <summary>Порушення інваріанта домену → 409 (або 400 для некоректних значень VO).</summary>
public class DomainException(string message) : Exception(message);

public sealed class InvalidValueException(string field, string message) : DomainException(message)
{
    public string Field { get; } = field;
}

public sealed class NotFoundException(string entity, object key)
    : Exception($"{entity} '{key}' was not found");

/// <summary>Документ змінено іншим запитом (version не збігся) → 409.</summary>
public sealed class ConcurrencyException(string entity, object key)
    : Exception($"{entity} '{key}' was modified by another request. Reload and retry.");

public sealed class DuplicateException(string message) : Exception(message);
