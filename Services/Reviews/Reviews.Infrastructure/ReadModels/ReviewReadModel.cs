using AutoMapper;
using MongoDB.Bson;
using Reviews.Application.Common;

namespace Reviews.Infrastructure.ReadModels;

/// <summary>
/// Плоска read-модель документа reviews для запитів (CQRS read-side): читається проєкцією лише потрібних полів,
/// без відновлення агрегату. Поля — camelCase через глобальну конвенцію BsonMappings.
/// </summary>
public sealed class ReviewReadModel
{
    public ObjectId Id { get; set; }
    public long ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public AuthorReadModel Author { get; set; } = new();
    public int Rating { get; set; }
    public string Text { get; set; } = "";
    public List<CommentReadModel>? Comments { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public sealed class AuthorReadModel
{
    public string UserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public sealed class CommentReadModel
{
    public AuthorReadModel Author { get; set; } = new();
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>Read-модель → DTO: ObjectId → string, вкладені VO й масив коментарів.</summary>
public sealed class ReadModelProfile : Profile
{
    public ReadModelProfile()
    {
        CreateMap<ObjectId, string>().ConvertUsing(id => id.ToString());
        CreateMap<AuthorReadModel, AuthorDto>();
        CreateMap<CommentReadModel, CommentDto>();
        CreateMap<ReviewReadModel, ReviewDto>()
            .ForCtorParam(nameof(ReviewDto.Id), o => o.MapFrom(r => r.Id.ToString()))
            .ForCtorParam(nameof(ReviewDto.Comments), o => o.MapFrom(r => r.Comments ?? new List<CommentReadModel>()));
    }
}
