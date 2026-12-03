using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Repositories;

/// <summary>Write-сторона: репозиторій агрегату на MongoDB.Driver з оптимістичною конкурентністю за полем version.</summary>
public sealed class ReviewRepository(MongoDbContext context) : IReviewRepository
{
    private readonly IMongoCollection<Review> _reviews = context.Reviews;

    public async Task<Review?> GetByIdAsync(string id, CancellationToken ct = default)
        => ObjectId.TryParse(id, out _) ? await _reviews.Find(r => r.Id == id).FirstOrDefaultAsync(ct) : null;

    public Task<bool> ExistsAsync(long productId, string authorUserId, CancellationToken ct = default)
        => _reviews.Find(r => r.ProductId == productId && r.Author.UserId == authorUserId).AnyAsync(ct);

    public async Task AddAsync(Review review, CancellationToken ct = default)
    {
        try { await _reviews.InsertOneAsync(review, cancellationToken: ct); }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new DuplicateException($"User '{review.Author.UserId}' has already reviewed product {review.ProductId}");
        }
    }

    public async Task UpdateAsync(Review review, int expectedVersion, CancellationToken ct = default)
    {
        // Фільтр за Id + очікуваною версією: якщо хтось оновив документ раніше — MatchedCount = 0.
        var result = await _reviews.ReplaceOneAsync(r => r.Id == review.Id && r.Version == expectedVersion, review, cancellationToken: ct);
        if (result.MatchedCount == 0)
        {
            if (!await _reviews.Find(r => r.Id == review.Id).AnyAsync(ct)) throw new NotFoundException(nameof(Review), review.Id);
            throw new ConcurrencyException(nameof(Review), review.Id);
        }
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
        => ObjectId.TryParse(id, out _) && (await _reviews.DeleteOneAsync(r => r.Id == id, ct)).DeletedCount == 1;
}

/// <summary>Read-сторона: фільтрація, сортування і Skip/Limit виконуються в MongoDB; CountDocuments — окремо.</summary>
public sealed class ReviewQueries(MongoDbContext context) : IReviewQueries
{
    private readonly IMongoCollection<Review> _reviews = context.Reviews;

    public async Task<Review?> GetByIdAsync(string id, CancellationToken ct = default)
        => ObjectId.TryParse(id, out _) ? await _reviews.Find(r => r.Id == id).FirstOrDefaultAsync(ct) : null;

    public async Task<(IReadOnlyList<Review> Items, long Total)> GetListAsync(ReviewFilter f, CancellationToken ct = default)
    {
        var b = Builders<Review>.Filter;
        var filter = b.Empty;
        if (f.ProductId is not null) filter &= b.Eq(r => r.ProductId, f.ProductId.Value);
        if (!string.IsNullOrWhiteSpace(f.AuthorUserId)) filter &= b.Eq(r => r.Author.UserId, f.AuthorUserId);
        if (f.MinRating is not null) filter &= b.Gte("rating", f.MinRating.Value);
        if (!string.IsNullOrWhiteSpace(f.Search)) filter &= b.Text(f.Search);           // text-індекс

        var field = f.SortBy == "rating" ? "rating" : "createdAt";
        var sort = f.Descending ? Builders<Review>.Sort.Descending(field) : Builders<Review>.Sort.Ascending(field);

        var total = await _reviews.CountDocumentsAsync(filter, cancellationToken: ct);
        var items = await _reviews.Find(filter).Sort(sort.Ascending("_id"))
            .Skip((f.Page - 1) * f.PageSize).Limit(f.PageSize).ToListAsync(ct);
        return (items, total);
    }
}
