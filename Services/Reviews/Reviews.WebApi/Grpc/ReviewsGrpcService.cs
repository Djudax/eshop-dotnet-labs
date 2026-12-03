using Grpc.Core;
using MediatR;
using Reviews.Application.Queries;
using Reviews.Grpc;

namespace Reviews.WebApi.Grpc;

/// <summary>gRPC-адаптер: делегує в той самий CQRS-запит (ISender), що й REST-контролер.</summary>
public sealed class ReviewsGrpcService(ISender sender) : ReviewsGrpc.ReviewsGrpcBase
{
    public override async Task<ProductReviewsReply> GetProductReviews(GetProductReviewsRequest request, ServerCallContext context)
    {
        if (request.ProductId <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "product_id must be positive"));
        if (request.Take is < 1 or > 20)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "take must be between 1 and 20"));

        var page = await sender.Send(new GetReviewsQuery(ProductId: request.ProductId, PageSize: request.Take), context.CancellationToken);

        var reply = new ProductReviewsReply
        {
            ProductId = request.ProductId,
            TotalCount = page.TotalCount,
            AverageRating = page.Items.Count == 0 ? 0 : Math.Round(page.Items.Average(r => r.Rating), 2)
        };
        reply.Latest.AddRange(page.Items.Select(r => new ReviewItem { Id = r.Id, Rating = r.Rating, Text = r.Text, Author = r.Author.DisplayName }));
        return reply;
    }
}
