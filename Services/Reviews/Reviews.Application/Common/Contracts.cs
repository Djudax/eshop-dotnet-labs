using AutoMapper;
using MediatR;
using Reviews.Domain.Entities;

namespace Reviews.Application.Common;

// ---------- Базові CQRS-контракти ----------
/// <summary>Команда (змінює стан) без результату.</summary>
public interface ICommand : IRequest;
/// <summary>Команда з результатом.</summary>
public interface ICommand<out TResult> : IRequest<TResult>;
/// <summary>Запит (лише читання).</summary>
public interface IQuery<out TResult> : IRequest<TResult>;

// ---------- DTO ----------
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

/// <summary>
/// Read-сторона CQRS (інтерфейс у внутрішньому шарі Application, реалізація — Infrastructure):
/// читає MongoDB проєкцією одразу в DTO, пагінація — Skip/Limit на сервері.
/// </summary>
public interface IReviewQueries
{
    Task<ReviewDto?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<PagedResult<ReviewDto>> GetListAsync(ReviewFilter filter, CancellationToken ct = default);
}

/// <summary>Мапінг агрегату → DTO (VO Author/Rating, вкладений масив Comments) для відповідей команд.</summary>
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
