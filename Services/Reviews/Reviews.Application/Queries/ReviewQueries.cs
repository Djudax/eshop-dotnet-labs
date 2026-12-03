using AutoMapper;
using FluentValidation;
using MediatR;
using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;

namespace Reviews.Application.Queries;

public record GetReviewByIdQuery(string Id) : IRequest<ReviewDto>;

public class GetReviewByIdValidator : AbstractValidator<GetReviewByIdQuery>
{
    public GetReviewByIdValidator() => RuleFor(x => x.Id).NotEmpty().Length(24).Matches("^[0-9a-fA-F]{24}$");
}

public class GetReviewByIdHandler(IReviewQueries queries, IMapper mapper) : IRequestHandler<GetReviewByIdQuery, ReviewDto>
{
    public async Task<ReviewDto> Handle(GetReviewByIdQuery q, CancellationToken ct)
        => mapper.Map<ReviewDto>(await queries.GetByIdAsync(q.Id, ct) ?? throw new NotFoundException(nameof(Review), q.Id));
}

public record GetReviewsQuery(long? ProductId = null, string? AuthorUserId = null, int? MinRating = null, string? Search = null,
    string SortBy = "createdAt", string SortDir = "desc", int Page = 1, int PageSize = 20) : IRequest<PagedResult<ReviewDto>>;

public class GetReviewsValidator : AbstractValidator<GetReviewsQuery>
{
    public GetReviewsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.MinRating).InclusiveBetween(1, 5).When(x => x.MinRating is not null);
        RuleFor(x => x.SortBy).Must(s => s is "createdAt" or "rating").WithMessage("SortBy must be 'createdAt' or 'rating'");
        RuleFor(x => x.SortDir).Must(s => s is "asc" or "desc");
    }
}

public class GetReviewsHandler(IReviewQueries queries, IMapper mapper) : IRequestHandler<GetReviewsQuery, PagedResult<ReviewDto>>
{
    public async Task<PagedResult<ReviewDto>> Handle(GetReviewsQuery q, CancellationToken ct)
    {
        var (items, total) = await queries.GetListAsync(new ReviewFilter(q.ProductId, q.AuthorUserId, q.MinRating, q.Search,
            q.SortBy, q.SortDir == "desc", q.Page, q.PageSize), ct);
        return new PagedResult<ReviewDto>(mapper.Map<List<ReviewDto>>(items), total, q.Page, q.PageSize);
    }
}
