using System.Globalization;
using Catalog.Bll.Dto;
using Catalog.Bll.Services;
using Catalog.Domain.Exceptions;
using Catalog.Grpc;
using Grpc.Core;

namespace Catalog.Api.Grpc;

/// <summary>gRPC-адаптер над BLL: та сама бізнес-логіка й кеш, що й у REST, лише інший транспорт.</summary>
public sealed class CatalogGrpcService(IProductService products, ILogger<CatalogGrpcService> logger) : CatalogGrpc.CatalogGrpcBase
{
    private const int MaxBatch = 100;

    public override async Task<ProductReply> GetProduct(GetProductRequest request, ServerCallContext context)
    {
        if (request.Id <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "id must be positive"));
        try
        {
            return ToReply(await products.GetByIdAsync(request.Id, context.CancellationToken));
        }
        catch (EntityNotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
    }

    public override async Task<ProductsReply> GetProductsByIds(GetProductsByIdsRequest request, ServerCallContext context)
    {
        if (request.Ids.Count == 0 || request.Ids.Count > MaxBatch)
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"ids must contain 1..{MaxBatch} items"));
        if (request.Ids.Any(id => id <= 0))
            throw new RpcException(new Status(StatusCode.InvalidArgument, "all ids must be positive"));

        var reply = new ProductsReply();
        foreach (var id in request.Ids.Distinct())
        {
            try { reply.Products.Add(ToReply(await products.GetByIdAsync(id, context.CancellationToken))); }
            catch (EntityNotFoundException) { reply.NotFoundIds.Add(id); }
        }
        logger.LogInformation("gRPC batch returned {Found} products, {Missing} not found", reply.Products.Count, reply.NotFoundIds.Count);
        return reply;
    }

    private static ProductReply ToReply(ProductDetailsDto p)
    {
        var reply = new ProductReply
        {
            Id = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Price = p.Price.ToString(CultureInfo.InvariantCulture),
            AvailableStock = p.AvailableStock,
            BrandName = p.BrandName,
            Description = p.Description
        };
        reply.Images.AddRange(p.Images);
        return reply;
    }
}
