using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.ValueObjects;

namespace Reviews.Domain.Entities;

/// <summary>
/// Агрегат «Відгук» (колекція reviews): вбудовані Author і Comments, посилання ProductId (Каталог, без FK)
/// і денормалізована назва товару (політика дублювання з README).
/// Стан змінюється лише методами; колекція коментарів закрита (IReadOnlyCollection).
/// </summary>
public class Review : BaseEntity
{
    public const int MaxTextLength = 4000;
    public const int MaxComments = 200;

    private readonly List<Comment> _comments = new();

    public long ProductId { get; private set; }
    public string ProductName { get; private set; } = "";
    public Author Author { get; private set; } = null!;
    public Rating Rating { get; private set; } = null!;
    public string Text { get; private set; } = "";
    public IReadOnlyCollection<Comment> Comments => _comments.AsReadOnly();

    private Review() { }                                   // для десеріалізації

    public static Review Create(long productId, string productName, Author author, Rating rating, string text)
    {
        if (productId <= 0) throw new InvalidValueException(nameof(ProductId), "ProductId must be positive");
        if (string.IsNullOrWhiteSpace(productName)) throw new InvalidValueException(nameof(ProductName), "ProductName is required");
        var review = new Review
        {
            ProductId = productId,
            ProductName = productName.Trim(),
            Author = author,
            Rating = rating,
            CreatedAt = DateTime.UtcNow
        };
        review.SetText(text);
        return review;
    }

    public void Edit(Rating rating, string text)
    {
        Rating = rating;
        SetText(text);
        Touch();
    }

    public void AddComment(Author author, string text)
    {
        if (_comments.Count >= MaxComments)
            throw new DomainException($"Review already has the maximum of {MaxComments} comments; use a discussion instead");
        _comments.Add(new Comment(author, text, DateTime.UtcNow));
        Touch();
    }

    /// <summary>Оновлення денормалізованої копії назви (подія «товар перейменовано» з Каталогу).</summary>
    public void RenameProduct(string productName)
    {
        if (string.IsNullOrWhiteSpace(productName)) throw new InvalidValueException(nameof(ProductName), "ProductName is required");
        ProductName = productName.Trim();
        Touch();
    }

    private void SetText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength)
            throw new InvalidValueException(nameof(Text), $"Text must be 1..{MaxTextLength} characters");
        Text = text.Trim();
    }
}
