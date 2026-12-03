using AutoMapper;
using Reviews.Domain.Entities;

namespace Reviews.Application.Common;

public record AuthorDto(string UserId, string DisplayName);
public record CommentDto(AuthorDto Author, string Text, DateTime CreatedAt);
public record ReviewDto(string Id, long ProductId, string ProductName, AuthorDto Author, int Rating,
    string Text, IReadOnlyList<CommentDto> Comments, int Version, DateTime CreatedAt, DateTime? UpdatedAt);

public record PagedResult<T>(IReadOnlyList<T> Items, long TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}

public record ReviewFilter(long? ProductId, string? AuthorUserId, int? MinRating, string? Search,
    string SortBy, bool Descending, int Page, int PageSize);

/// <summary>Read-сторона CQRS: запити читають MongoDB напряму (без агрегатної логіки), пагінація — Skip/Limit у БД.</summary>
public interface IReviewQueries
{
    Task<Review?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<(IReadOnlyList<Review> Items, long Total)> GetListAsync(ReviewFilter filter, CancellationToken ct = default);
}

public class ReviewsProfile : Profile
{
    public ReviewsProfile()
    {
        CreateMap<Domain.ValueObjects.Author, AuthorDto>();
        CreateMap<Domain.ValueObjects.Comment, CommentDto>();
        CreateMap<Review, ReviewDto>()
            .ForCtorParam(nameof(ReviewDto.Rating), o => o.MapFrom(r => r.Rating.Value))
            .ForCtorParam(nameof(ReviewDto.Comments), o => o.MapFrom(r => r.Comments));
    }
}
