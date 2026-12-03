using FluentValidation;
using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using MediatR;

namespace Reviews.Application.Queries;

public record GetReviewByIdQuery(string Id) : IQuery<ReviewDto>;

public class GetReviewByIdValidator : AbstractValidator<GetReviewByIdQuery>
{
    public GetReviewByIdValidator() => RuleFor(x => x.Id).MustBeObjectId();
}

/// <summary>Обробник запиту лише викликає інтерфейс читання — без репозиторію агрегату й без мапінгу сутностей.</summary>
public class GetReviewByIdHandler(IReviewQueries queries) : IRequestHandler<GetReviewByIdQuery, ReviewDto>
{
    public async Task<ReviewDto> Handle(GetReviewByIdQuery q, CancellationToken ct)
        => await queries.GetByIdAsync(q.Id, ct) ?? throw new NotFoundException(nameof(Review), q.Id);
}

public record GetReviewsQuery(long? ProductId = null, string? AuthorUserId = null, int? MinRating = null, string? Search = null,
    string SortBy = "createdAt", string SortDir = "desc", int Page = 1, int PageSize = 20) : IQuery<PagedResult<ReviewDto>>;

public class GetReviewsValidator : AbstractValidator<GetReviewsQuery>
{
    public GetReviewsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.ProductId).GreaterThan(0).When(x => x.ProductId is not null);
        RuleFor(x => x.MinRating).InclusiveBetween(1, 5).When(x => x.MinRating is not null);
        RuleFor(x => x.Search).MaximumLength(200);
        RuleFor(x => x.SortBy).Must(s => s is "createdAt" or "rating").WithMessage("SortBy must be 'createdAt' or 'rating'");
        RuleFor(x => x.SortDir).Must(s => s is "asc" or "desc").WithMessage("SortDir must be 'asc' or 'desc'");
    }
}

public class GetReviewsHandler(IReviewQueries queries) : IRequestHandler<GetReviewsQuery, PagedResult<ReviewDto>>
{
    public Task<PagedResult<ReviewDto>> Handle(GetReviewsQuery q, CancellationToken ct)
        => queries.GetListAsync(new ReviewFilter(q.ProductId, q.AuthorUserId, q.MinRating, q.Search,
            q.SortBy, q.SortDir == "desc", q.Page, q.PageSize), ct);
}
