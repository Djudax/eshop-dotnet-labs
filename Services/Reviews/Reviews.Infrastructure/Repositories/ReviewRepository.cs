using AutoMapper;
using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;
using Reviews.Infrastructure.ReadModels;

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
        // Фільтр Id + очікувана версія: якщо документ уже оновив інший запит — MatchedCount = 0 → 409.
        var filter = Builders<Review>.Filter.Eq(r => r.Id, review.Id) & Builders<Review>.Filter.Eq(r => r.Version, expectedVersion);
        var result = await _reviews.ReplaceOneAsync(filter, review, cancellationToken: ct);
        if (result.MatchedCount == 0)
        {
            if (!await _reviews.Find(r => r.Id == review.Id).AnyAsync(ct)) throw new NotFoundException(nameof(Review), review.Id);
            throw new ConcurrencyException(nameof(Review), review.Id);
        }
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken ct = default)
        => ObjectId.TryParse(id, out _) && (await _reviews.DeleteOneAsync(r => r.Id == id, ct)).DeletedCount == 1;
}

/// <summary>
/// Read-сторона: фільтр ($match), сортування, Skip/Limit і проєкція лише потрібних полів виконуються в MongoDB;
/// результат одразу мапиться в DTO (агрегат не відновлюється).
/// </summary>
public sealed class ReviewQueries(MongoDbContext context, IMapper mapper) : IReviewQueries
{
    private readonly IMongoCollection<ReviewReadModel> _reviews =
        context.Database.GetCollection<ReviewReadModel>(context.Reviews.CollectionNamespace.CollectionName);

    private static readonly ProjectionDefinition<ReviewReadModel, ReviewReadModel> DetailsProjection =
        Builders<ReviewReadModel>.Projection
            .Include(r => r.ProductId).Include(r => r.ProductName).Include(r => r.Author).Include(r => r.Rating)
            .Include(r => r.Text).Include(r => r.Comments).Include(r => r.Version)
            .Include(r => r.CreatedAt).Include(r => r.UpdatedAt);

    // У списку коментарі не потрібні — не тягнемо вкладений масив з БД.
    private static readonly ProjectionDefinition<ReviewReadModel, ReviewReadModel> ListProjection =
        Builders<ReviewReadModel>.Projection
            .Include(r => r.ProductId).Include(r => r.ProductName).Include(r => r.Author).Include(r => r.Rating)
            .Include(r => r.Text).Include(r => r.Version).Include(r => r.CreatedAt).Include(r => r.UpdatedAt);

    public async Task<ReviewDto?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(id, out var objectId)) return null;
        var doc = await _reviews.Find(r => r.Id == objectId).Project(DetailsProjection).FirstOrDefaultAsync(ct);
        return doc is null ? null : mapper.Map<ReviewDto>(doc);
    }

    public async Task<PagedResult<ReviewDto>> GetListAsync(ReviewFilter f, CancellationToken ct = default)
    {
        var b = Builders<ReviewReadModel>.Filter;
        var filter = b.Empty;
        if (f.ProductId is not null) filter &= b.Eq(r => r.ProductId, f.ProductId.Value);
        if (!string.IsNullOrWhiteSpace(f.AuthorUserId)) filter &= b.Eq(r => r.Author.UserId, f.AuthorUserId);
        if (f.MinRating is not null) filter &= b.Gte(r => r.Rating, f.MinRating.Value);
        if (!string.IsNullOrWhiteSpace(f.Search)) filter &= b.Text(f.Search);            // text-індекс

        var s = Builders<ReviewReadModel>.Sort;
        var sort = f.SortBy == "rating"
            ? (f.Descending ? s.Descending(r => r.Rating) : s.Ascending(r => r.Rating))
            : (f.Descending ? s.Descending(r => r.CreatedAt) : s.Ascending(r => r.CreatedAt));

        var totalTask = _reviews.CountDocumentsAsync(filter, cancellationToken: ct);
        var itemsTask = _reviews.Find(filter)
            .Sort(s.Combine(sort, s.Ascending(r => r.Id)))
            .Skip((f.Page - 1) * f.PageSize)
            .Limit(f.PageSize)
            .Project(ListProjection)
            .ToListAsync(ct);
        await Task.WhenAll(totalTask, itemsTask);

        return new PagedResult<ReviewDto>(mapper.Map<List<ReviewDto>>(itemsTask.Result), totalTask.Result, f.Page, f.PageSize);
    }
}
