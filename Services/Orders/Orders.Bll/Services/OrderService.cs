using System.Data;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Orders.Bll.Dto;
using Orders.Dal.Interfaces;
using Orders.Domain;
using Orders.Domain.Exceptions;

namespace Orders.Bll.Services;

public interface IOrderService
{
    Task<OrderDto> GetByIdAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<OrderDto>> GetByCustomerAsync(long customerId, string? status, CancellationToken ct);
    Task<OrderDto> CreateAsync(CreateOrderDto input, CancellationToken ct);
    Task ConfirmOrderAsync(long orderId, CancellationToken ct);
    Task ChangeStatusAsync(long orderId, string status, CancellationToken ct);
    Task DeleteAsync(long orderId, CancellationToken ct);
}

/// <summary>Єдиний власник бізнес-логіки замовлень. Працює лише через Unit of Work.</summary>
public sealed class OrderService(IUnitOfWork uow, IMapper mapper, ILogger<OrderService> logger) : IOrderService
{
    /// <summary>Власне джерело spans бізнес-операцій (підключене в ServiceDefaults як "Orders.*").</summary>
    public static readonly System.Diagnostics.ActivitySource Activity = new("Orders.Bll");

    public async Task<OrderDto> GetByIdAsync(long id, CancellationToken ct)
    {
        var order = await uow.Orders.GetWithItemsAsync(id, ct)
                    ?? throw new NotFoundException($"Order {id} not found");
        return mapper.Map<OrderDto>(order);
    }

    public async Task<IReadOnlyList<OrderDto>> GetByCustomerAsync(long customerId, string? status, CancellationToken ct)
        => mapper.Map<List<OrderDto>>(await uow.Orders.GetByCustomerAsync(customerId, status, ct));

    /// <summary>
    /// Транзакційна операція: Orders + OrderDetails + OrderItems (3 таблиці, 2 репозиторії).
    /// Назва й ціна товару беруться з Products і записуються як ЗНІМОК (політика дублювання Лаб. 01).
    /// </summary>
    public async Task<OrderDto> CreateAsync(CreateOrderDto input, CancellationToken ct)
    {
        // бізнес-валідація: правила, що потребують стану БД
        if (input.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
            throw new ValidationException("Duplicate products in order",
                new Dictionary<string, string[]> { ["Items"] = ["Each product may appear only once"] });

        using var span = Activity.StartActivity("order.create");
        span?.SetTag("customer.id", input.CustomerId);
        span?.SetTag("order.items_count", input.Items.Count);
        await uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            _ = await uow.Customers.GetByIdAsync(input.CustomerId, ct)
                ?? throw new NotFoundException($"Customer {input.CustomerId} not found");

            var products = (await uow.Products.GetByIdsAsync(input.Items.Select(i => i.ProductId), ct))
                .ToDictionary(p => p.Id);

            var orderId = await uow.Orders.AddAsync(new Order { CustomerId = input.CustomerId }, ct);
            await uow.Orders.AddDetailsAsync(new OrderDetails
            {
                OrderId = orderId, ShippingAddress = input.ShippingAddress, City = input.City,
                PostalCode = input.PostalCode, Comment = input.Comment
            }, ct);

            foreach (var line in input.Items)
            {
                if (!products.TryGetValue(line.ProductId, out var product))
                    throw new NotFoundException($"Product {line.ProductId} not found");
                if (product.Stock < line.Units)
                    throw new BusinessConflictException($"Only {product.Stock} units of '{product.Name}' available");

                await uow.Orders.AddItemAsync(new OrderItem
                {
                    OrderId = orderId, ProductId = product.Id,
                    ProductName = product.Name,          // знімок
                    UnitPrice = product.Price,           // знімок
                    Units = line.Units
                }, ct);
            }
            await uow.Orders.RecalculateTotalAsync(orderId, ct);
            await uow.CommitAsync(ct);
            span?.SetTag("order.id", orderId);
            span?.AddEvent(new System.Diagnostics.ActivityEvent("order.created"));

            logger.LogInformation("Order {OrderId} created for customer {CustomerId} with {ItemsCount} items",
                orderId, input.CustomerId, input.Items.Count);
            return await GetByIdAsync(orderId, ct);
        }
        catch
        {
            await uow.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Підтвердження: статус (OrderRepository → usp_ChangeOrderStatus) + списання залишку
    /// (ProductRepository) в ОДНІЙ транзакції. Брак товару → BusinessConflict → відкат статусу.
    /// </summary>
    public async Task ConfirmOrderAsync(long orderId, CancellationToken ct)
    {
        using var span = Activity.StartActivity("order.confirm");
        span?.SetTag("order.id", orderId);
        await uow.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var order = await uow.Orders.GetWithItemsAsync(orderId, ct)
                        ?? throw new NotFoundException($"Order {orderId} not found");
            if (order.Items.Count == 0)
                throw new BusinessConflictException($"Order {orderId} has no items");

            await uow.Orders.ConfirmAsync(orderId, ct);                 // допустимість переходу перевіряє процедура
            foreach (var item in order.Items)
                await uow.Products.DecreaseStockAsync(item.ProductId, item.Units, ct);

            await uow.CommitAsync(ct);
            logger.LogInformation("Order {OrderId} confirmed, {ItemsCount} items, status {Status}",
                orderId, order.Items.Count, OrderStatus.StockConfirmed);
        }
        catch (Exception ex)
        {
            span?.SetStatus(System.Diagnostics.ActivityStatusCode.Error, ex.Message);
            logger.LogWarning("Order {OrderId} confirmation rolled back: {Reason}", orderId, ex.Message);
            await uow.RollbackAsync(ct);                                // статус повертається назад
            throw;
        }
    }

    public async Task ChangeStatusAsync(long orderId, string status, CancellationToken ct)
    {
        await uow.Orders.ChangeStatusAsync(orderId, status, ct);
        logger.LogInformation("Order {OrderId} status changed to {Status}", orderId, status);
    }

    public async Task DeleteAsync(long orderId, CancellationToken ct)
    {
        if (!await uow.Orders.DeleteAsync(orderId, ct))
            throw new NotFoundException($"Order {orderId} not found");
    }
}
