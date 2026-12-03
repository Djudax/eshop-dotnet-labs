using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;

namespace Reviews.Infrastructure.Persistence;

/// <summary>
/// На старті: автоматично створює індекси (CreateMany ідемпотентний) і сідить дані
/// без дублів (вставка лише якщо немає відгуку з тим самим productId + author.userId).
/// </summary>
public sealed class MongoInitializer(MongoDbContext context, IOptions<MongoDbSettings> options, ILogger<MongoInitializer> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            await EnsureIndexesAsync(ct);
            if (options.Value.SeedOnStartup) await SeedAsync(ct);
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            logger.LogError(ex, "MongoDB initialization failed");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    private async Task EnsureIndexesAsync(CancellationToken ct)
    {
        var keys = Builders<Review>.IndexKeys;
        await context.Reviews.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Review>(keys.Ascending(r => r.ProductId).Ascending("author.userId"),
                new CreateIndexOptions { Name = "ux_reviews_product_author", Unique = true }),
            new CreateIndexModel<Review>(keys.Ascending(r => r.ProductId).Descending(r => r.CreatedAt),
                new CreateIndexOptions { Name = "ix_reviews_product_created" }),
            new CreateIndexModel<Review>(keys.Text(r => r.Text),
                new CreateIndexOptions { Name = "tx_reviews_text" })
        ], ct);
        logger.LogInformation("MongoDB indexes ensured for {Collection}", options.Value.ReviewsCollection);
    }

    private async Task SeedAsync(CancellationToken ct)
    {
        var seed = new[]
        {
            Review.Create(1, "Ноутбук X15", new Author("u-17", "Олена"), new Rating(5), "Чудовий екран"),
            Review.Create(1, "Ноутбук X15", new Author("u-21", "Андрій"), new Rating(4), "Трохи важкий"),
            Review.Create(4, "Книга «Чистий код»", new Author("u-30", "Sean O'Brien"), new Rating(5), "Must read"),
            Review.Create(3, "Навушники Q3", new Author("u-17", "Олена"), new Rating(3), "Шумоподавлення середнє"),
        };
        seed[0].AddComment(new Author("u-21", "Андрій"), "Згоден");

        var added = 0;
        foreach (var review in seed)
        {
            var exists = await context.Reviews
                .Find(r => r.ProductId == review.ProductId && r.Author.UserId == review.Author.UserId).AnyAsync(ct);
            if (exists) continue;
            await context.Reviews.InsertOneAsync(review, cancellationToken: ct);
            added++;
        }
        logger.LogInformation("Reviews seeding finished: {Added} inserted", added);
    }
}
