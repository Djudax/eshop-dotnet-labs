using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Catalog.Dal.Seeding;

/// <summary>
/// Програмний сідінг (після MigrateAsync). Ідемпотентний: кожен товар вставляється лише якщо його SKU ще немає.
/// Довідники (Brands, Categories) сідяться статично через HasData у конфігураціях → FK-цілісність збережено.
/// </summary>
public static class DbInitializer
{
    public static async Task MigrateAndSeedAsync(IServiceProvider services, bool seed, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Catalog.Seeding");

        await db.Database.MigrateAsync(ct);
        if (seed) await SeedAsync(db, logger, ct);
    }

    public static async Task SeedAsync(CatalogDbContext db, ILogger logger, CancellationToken ct = default)
    {
        var existing = await db.Products.Select(p => p.Sku).ToListAsync(ct);
        var added = 0;

        foreach (var p in BuildProducts().Where(p => !existing.Contains(p.Sku)))
        {
            db.Products.Add(p);
            added++;
        }

        if (added > 0) await db.SaveChangesAsync(ct);
        logger.LogInformation("Catalog seeding finished: {Added} products added, {Existing} already present", added, existing.Count);
    }

    private static IEnumerable<Product> BuildProducts()
    {
        var laptop = new Product("Ноутбук X15", "LAP-X15", 32999m, brandId: 1);
        laptop.AddStock(10);
        laptop.SetDetail("15.6\" IPS, 16 GB RAM, 512 GB SSD", "Lenovo");
        laptop.AddImage("/img/lap-x15-1.jpg");
        laptop.AddImage("/img/lap-x15-2.jpg");
        laptop.AssignCategory(1);
        yield return laptop;

        var phone = new Product("Смартфон A7", "PHN-A7", 14999m, brandId: 2);
        phone.AddStock(25);
        phone.SetDetail("6.5\" AMOLED, 128 GB", "Samsung");
        phone.AddImage("/img/phn-a7.jpg");
        phone.AssignCategory(1);
        yield return phone;

        var headphones = new Product("Навушники Q3", "HDP-Q3", 4999m, brandId: 3);
        headphones.AddStock(40);
        headphones.SetDetail("Bluetooth 5.3, ANC", "Sony");
        headphones.AssignCategory(1);
        headphones.AssignCategory(3);                                   // M:N — товар у двох категоріях
        yield return headphones;

        var book = new Product("Книга «Чистий код»", "BK-CS01", 650m, brandId: 1);
        book.AddStock(100);
        book.AssignCategory(2);
        yield return book;

        // Додаткові товари — щоб пагінація (page=2&pageSize=5) мала що показати.
        string[] names = ["Монітор M27", "Клавіатура K1", "Миша G5", "Планшет T10", "Колонка S2", "Смарт-годинник W4", "Роутер R6", "Повербанк P20"];
        for (var i = 0; i < names.Length; i++)
        {
            var p = new Product(names[i], $"ACC-{i + 1:D3}", 500m + i * 750m, brandId: i % 3 + 1);
            p.AddStock(5 + i);
            p.AssignCategory(i % 2 == 0 ? 1 : 3);
            yield return p;
        }
    }
}
