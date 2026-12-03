using System.ComponentModel.DataAnnotations;

namespace Orders.Bll.Dto;

// ---- Вихідні DTO (лише дані, без логіки) ----
public record OrderItemDto(long ProductId, string ProductName, decimal UnitPrice, decimal Discount, int Units);

public record OrderDto(long Id, long CustomerId, string Status, DateTime OrderDate, decimal TotalAmount,
                       IReadOnlyList<OrderItemDto> Items);

public record CustomerDto(long Id, string Email, string FullName, string? Phone);

public record ProductDto(long Id, string Sku, string Name, decimal Price, int Stock);

// ---- Вхідні DTO: базова модельна валідація DataAnnotations (рівень API) ----
public class CreateOrderItemDto
{
    [Range(1, long.MaxValue)] public long ProductId { get; set; }
    [Range(1, 1000)] public int Units { get; set; }
}

public class CreateOrderDto
{
    [Range(1, long.MaxValue)] public long CustomerId { get; set; }

    [Required, StringLength(400, MinimumLength = 3)] public string ShippingAddress { get; set; } = "";
    [Required, StringLength(100)] public string City { get; set; } = "";
    [StringLength(20)] public string? PostalCode { get; set; }
    [StringLength(1000)] public string? Comment { get; set; }

    [Required, MinLength(1)] public List<CreateOrderItemDto> Items { get; set; } = new();
}

public class ChangeStatusDto
{
    [Required, RegularExpression("^(AwaitingValidation|StockConfirmed|Paid|Shipped|Cancelled)$")]
    public string Status { get; set; } = "";
}

public class CreateCustomerDto
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(200, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Phone, StringLength(30)] public string? Phone { get; set; }
}
