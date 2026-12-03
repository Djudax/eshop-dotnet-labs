using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;

namespace Reviews.Infrastructure.Persistence;

/// <summary>Контракт початкового наповнення.</summary>
public interface IDataSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

/// <summary>Сервіс створення індексів (складений, unique, text). CreateMany ідемпотентний.</summary>
public sealed class MongoIndexService(MongoDbContext context, ILogger<MongoIndexService> logger)
{
    public async Task EnsureIndexesAsync(CancellationToken ct = default)
    {
        var keys = Builders<Review>.IndexKeys;
        var names = await context.Reviews.Indexes.CreateManyAsync(
        [
            // unique: один відгук користувача на товар
            new CreateIndexModel<Review>(keys.Ascending(r => r.ProductId).Ascending(r => r.Author.UserId),
                new CreateIndexOptions { Name = "ux_reviews_product_author", Unique = true }),
            // складений: відгуки товару, найновіші першими (основний запит списку)
            new CreateIndexModel<Review>(keys.Ascending(r => r.ProductId).Descending(r => r.CreatedAt),
                new CreateIndexOptions { Name = "ix_reviews_product_created" }),
            // складений: фільтр за рейтингом + сортування
            new CreateIndexModel<Review>(keys.Ascending(r => r.ProductId).Descending(r => r.Rating),
                new CreateIndexOptions { Name = "ix_reviews_product_rating" }),
            // text: повнотекстовий пошук ?search=
            new CreateIndexModel<Review>(keys.Text(r => r.Text).Text(r => r.ProductName),
                new CreateIndexOptions { Name = "tx_reviews_text" })
        ], ct);
        logger.LogInformation("MongoDB indexes ensured: {Indexes}", string.Join(", ", names));
    }
}

/// <summary>Ідемпотентний сідінг: перевіряє наявність за природним ключем (productId + author.userId) і вставляє InsertMany лише відсутні.</summary>
public sealed class ReviewsDataSeeder(MongoDbContext context, ILogger<ReviewsDataSeeder> logger) : IDataSeeder
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var seed = new List<Review>
        {
            Review.Create(1, "Ноутбук X15", new Author("u-17", "Олена"), new Rating(5), "Чудовий екран"),
            Review.Create(1, "Ноутбук X15", new Author("u-21", "Андрій"), new Rating(4), "Трохи важкий"),
            Review.Create(4, "Книга «Чистий код»", new Author("u-30", "Sean O'Brien"), new Rating(5), "Must read"),
            Review.Create(3, "Навушники Q3", new Author("u-17", "Олена"), new Rating(3), "Шумоподавлення середнє"),
            Review.Create(2, "Смартфон A7", new Author("u-42", "Ірина"), new Rating(4), "Гарна камера за свої гроші"),
        };
        seed[0].AddComment(new Author("u-21", "Андрій"), "Згоден");

        var existingKeys = (await context.Reviews.Find(FilterDefinition<Review>.Empty)
                .Project(r => new { r.ProductId, r.Author.UserId }).ToListAsync(ct))
            .Select(k => (k.ProductId, k.UserId)).ToHashSet();

        var missing = seed.Where(r => !existingKeys.Contains((r.ProductId, r.Author.UserId))).ToList();
        if (missing.Count > 0)
            await context.Reviews.InsertManyAsync(missing, new InsertManyOptions { IsOrdered = false }, ct);

        logger.LogInformation("Reviews seeding finished: {Inserted} inserted, {Skipped} already present", missing.Count, seed.Count - missing.Count);
    }
}

/// <summary>На старті застосунку: індекси, потім (якщо MongoDb:SeedOnStartup) сідінг.</summary>
public sealed class MongoInitializer(IServiceProvider services, IOptions<MongoDbSettings> options, ILogger<MongoInitializer> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        using var scope = services.CreateScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<MongoIndexService>().EnsureIndexesAsync(ct);
            if (options.Value.SeedOnStartup)
                foreach (var seeder in scope.ServiceProvider.GetServices<IDataSeeder>())
                    await seeder.SeedAsync(ct);
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            logger.LogError(ex, "MongoDB initialization failed");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
