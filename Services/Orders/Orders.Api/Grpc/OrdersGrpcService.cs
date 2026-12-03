using System.Globalization;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Orders.Bll.Services;
using Orders.Domain.Exceptions;
using Orders.Grpc;

namespace Orders.Api.Grpc;

/// <summary>gRPC-адаптер над BLL замовлень (без власної бізнес-логіки).</summary>
public sealed class OrdersGrpcService(IOrderService orders) : OrdersGrpc.OrdersGrpcBase
{
    public override async Task<OrderReply> GetOrder(GetOrderRequest request, ServerCallContext context)
    {
        if (request.Id <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "id must be positive"));
        try
        {
            var o = await orders.GetByIdAsync(request.Id, context.CancellationToken);
            var reply = new OrderReply
            {
                Id = o.Id,
                CustomerId = o.CustomerId,
                Status = o.Status,
                OrderDate = Timestamp.FromDateTime(DateTime.SpecifyKind(o.OrderDate, DateTimeKind.Utc)),
                TotalAmount = o.TotalAmount.ToString(CultureInfo.InvariantCulture)
            };
            reply.Items.AddRange(o.Items.Select(i => new OrderItemReply
            {
                ProductId = i.ProductId,
                ProductName = i.ProductName,
                UnitPrice = i.UnitPrice.ToString(CultureInfo.InvariantCulture),
                Discount = i.Discount.ToString(CultureInfo.InvariantCulture),
                Units = i.Units
            }));
            return reply;
        }
        catch (NotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
    }
}
