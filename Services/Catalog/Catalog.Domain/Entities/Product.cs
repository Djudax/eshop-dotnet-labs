using Catalog.Domain.Exceptions;

namespace Catalog.Domain.Entities;

/// <summary>
/// Корінь агрегату «Товар» (аналог CatalogItem з eShop). Інваріанти захищені:
/// немає відкритих setter-ів, ціна перевіряється в конструкторі/ChangePrice, залишок — лише RemoveStock/AddStock.
/// </summary>
public class Product
{
    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public string Sku { get; private set; } = "";
    public decimal Price { get; private set; }
    public int AvailableStock { get; private set; }
    public int BrandId { get; private set; }
    public Brand? Brand { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; private set; } = [];

    public ProductDetail? Detail { get; private set; }                       // 1:1
    public List<ProductImage> Images { get; } = new();                       // 1:N
    public List<ProductCategory> ProductCategories { get; } = new();         // M:N через проміжну сутність

    private Product() { }                                                    // для EF Core

    public Product(string name, string sku, decimal price, int brandId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required");
        if (string.IsNullOrWhiteSpace(sku)) throw new DomainException("Sku is required");
        EnsurePositive(price);
        Name = name.Trim();
        Sku = sku.Trim().ToUpperInvariant();
        Price = price;
        BrandId = brandId;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required");
        Name = name.Trim();
    }

    public void ChangePrice(decimal newPrice)
    {
        EnsurePositive(newPrice);
        Price = newPrice;
    }

    public void RemoveStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive");
        if (AvailableStock < quantity)
            throw new DomainException($"Only {AvailableStock} units of '{Sku}' available");
        AvailableStock -= quantity;
    }

    public void AddStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive");
        AvailableStock += quantity;
    }

    public void SetDetail(string description, string? manufacturer)
    {
        if (Detail is null) Detail = new ProductDetail(description, manufacturer);
        else Detail.Update(description, manufacturer);
    }

    public void AddImage(string url) => Images.Add(new ProductImage(url, Images.Count));

    public void AssignCategory(int categoryId)
    {
        if (ProductCategories.Any(pc => pc.CategoryId == categoryId)) return;   // ідемпотентно
        ProductCategories.Add(new ProductCategory(categoryId));
    }

    private static void EnsurePositive(decimal price)
    {
        if (price <= 0) throw new DomainException("Price must be positive");
    }
}
