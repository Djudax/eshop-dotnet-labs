namespace Orders.Domain;

/// <summary>Покупець (таблиця dbo.Customers).</summary>
public class Customer
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Phone { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsDeleted { get; set; }
}

/// <summary>Локальна копія товару з Каталогу (dbo.Products).</summary>
public class Product
{
    public long Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool IsDeleted { get; set; }
}

/// <summary>Корінь агрегату «Замовлення» (dbo.Orders).</summary>
public class Order
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public string Status { get; set; } = OrderStatus.Submitted;
    public DateTime OrderDate { get; set; }
    public decimal TotalAmount { get; set; }
    public byte[]? RowVersion { get; set; }
    public OrderDetails? Details { get; set; }
    public List<OrderItem> Items { get; } = new();
}

/// <summary>1:1 з Order (dbo.OrderDetails).</summary>
public class OrderDetails
{
    public long OrderId { get; set; }
    public string ShippingAddress { get; set; } = "";
    public string City { get; set; } = "";
    public string? PostalCode { get; set; }
    public string? Comment { get; set; }
}

/// <summary>Позиція замовлення (M:N Orders↔Products). ProductName/UnitPrice — знімок.</summary>
public class OrderItem
{
    public long OrderId { get; set; }
    public long ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }
    public int Units { get; set; }
}

public static class OrderStatus
{
    public const string Submitted = "Submitted";
    public const string AwaitingValidation = "AwaitingValidation";
    public const string StockConfirmed = "StockConfirmed";
    public const string Paid = "Paid";
    public const string Shipped = "Shipped";
    public const string Cancelled = "Cancelled";
}
