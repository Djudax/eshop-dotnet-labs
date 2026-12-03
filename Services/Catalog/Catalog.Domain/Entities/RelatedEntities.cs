using Catalog.Domain.Exceptions;

namespace Catalog.Domain.Entities;

/// <summary>Довідник брендів (1:N до Product).</summary>
public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<Product> Products { get; } = new();
}

/// <summary>Довідник категорій (M:N до Product через ProductCategory).</summary>
public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<ProductCategory> ProductCategories { get; } = new();
}

/// <summary>1:1 — PK є водночас FK на Products.</summary>
public class ProductDetail
{
    public int ProductId { get; private set; }
    public string Description { get; private set; } = "";
    public string? Manufacturer { get; private set; }

    private ProductDetail() { }
    internal ProductDetail(string description, string? manufacturer) => Update(description, manufacturer);

    internal void Update(string description, string? manufacturer)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new DomainException("Description is required");
        Description = description;
        Manufacturer = manufacturer;
    }
}

/// <summary>1:N — зображення товару.</summary>
public class ProductImage
{
    public int Id { get; private set; }
    public int ProductId { get; private set; }
    public string Url { get; private set; } = "";
    public int SortOrder { get; private set; }

    private ProductImage() { }
    internal ProductImage(string url, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(url)) throw new DomainException("Image url is required");
        Url = url;
        SortOrder = sortOrder;
    }
}

/// <summary>
/// Явна проміжна сутність M:N з власним полем AddedAt
/// (автоматичне M:N EF Core не дозволило б зберігати додаткові дані).
/// </summary>
public class ProductCategory
{
    public int ProductId { get; private set; }
    public Product Product { get; private set; } = null!;
    public int CategoryId { get; private set; }
    public Category Category { get; private set; } = null!;
    public DateTime AddedAt { get; private set; } = DateTime.UtcNow;

    private ProductCategory() { }
    internal ProductCategory(int categoryId) => CategoryId = categoryId;
}
