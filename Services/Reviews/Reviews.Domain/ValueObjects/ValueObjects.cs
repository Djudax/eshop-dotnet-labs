using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;

namespace Reviews.Domain.ValueObjects;

/// <summary>Автор (вбудований документ). Незмінний: лише конструктор, без setter-ів.</summary>
public sealed class Author : ValueObject
{
    public string UserId { get; }
    public string DisplayName { get; }

    public Author(string userId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new InvalidValueException(nameof(UserId), "Author userId is required");
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 100)
            throw new InvalidValueException(nameof(DisplayName), "Author displayName must be 1..100 characters");
        UserId = userId.Trim();
        DisplayName = displayName.Trim();
    }

    protected override IEnumerable<object?> GetEqualityComponents() { yield return UserId; yield return DisplayName; }
}

/// <summary>Оцінка 1..5. Зберігається в MongoDB як int (власний серіалізатор в Infrastructure).</summary>
public sealed class Rating : ValueObject
{
    public const int Min = 1, Max = 5;
    public int Value { get; }

    public Rating(int value)
    {
        if (value is < Min or > Max) throw new InvalidValueException("Rating", $"Rating must be between {Min} and {Max}");
        Value = value;
    }

    public static implicit operator int(Rating r) => r.Value;
    protected override IEnumerable<object?> GetEqualityComponents() { yield return Value; }
    public override string ToString() => Value.ToString();
}

/// <summary>Коментар до відгуку (вбудований масив). Незмінний.</summary>
public sealed class Comment : ValueObject
{
    public const int MaxLength = 1000;
    public Author Author { get; }
    public string Text { get; }
    public DateTime CreatedAt { get; }

    public Comment(Author author, string text, DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength)
            throw new InvalidValueException(nameof(Text), $"Comment text must be 1..{MaxLength} characters");
        Author = author ?? throw new InvalidValueException(nameof(Author), "Comment author is required");
        Text = text.Trim();
        CreatedAt = createdAt;
    }

    protected override IEnumerable<object?> GetEqualityComponents() { yield return Author; yield return Text; yield return CreatedAt; }
}
