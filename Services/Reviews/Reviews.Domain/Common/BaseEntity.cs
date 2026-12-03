namespace Reviews.Domain.Common;

/// <summary>
/// Базова сутність: ідентичність (Id), аудит і версія для оптимістичної конкурентності.
/// Без атрибутів MongoDB — мапінг описано в Infrastructure через BsonClassMap.
/// </summary>
public abstract class BaseEntity
{
    public string Id { get; protected set; } = string.Empty;
    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; protected set; }
    public int Version { get; protected set; }

    protected void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        Version++;
    }

    public override bool Equals(object? obj)
        => obj is BaseEntity other && GetType() == other.GetType()
           && !string.IsNullOrEmpty(Id) && Id == other.Id;

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}

/// <summary>Базовий Value Object: рівність за значенням усіх компонентів, незмінність.</summary>
public abstract class ValueObject
{
    protected abstract IEnumerable<object?> GetEqualityComponents();

    public override bool Equals(object? obj)
        => obj is ValueObject other && GetType() == other.GetType()
           && GetEqualityComponents().SequenceEqual(other.GetEqualityComponents());

    public override int GetHashCode()
        => GetEqualityComponents().Aggregate(17, (hash, c) => HashCode.Combine(hash, c));

    public static bool operator ==(ValueObject? a, ValueObject? b) => Equals(a, b);
    public static bool operator !=(ValueObject? a, ValueObject? b) => !Equals(a, b);
}
