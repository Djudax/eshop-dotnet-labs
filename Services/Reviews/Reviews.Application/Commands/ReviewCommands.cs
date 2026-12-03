using AutoMapper;
using FluentValidation;
using MediatR;
using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;

namespace Reviews.Application.Commands;

// ---------- Create ----------
public record CreateReviewCommand(long ProductId, string ProductName, string UserId, string DisplayName, int Rating, string Text)
    : IRequest<ReviewDto>;

public class CreateReviewValidator : AbstractValidator<CreateReviewCommand>
{
    public CreateReviewValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.UserId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(Review.MaxTextLength);
    }
}

public class CreateReviewHandler(IReviewRepository repo, IMapper mapper) : IRequestHandler<CreateReviewCommand, ReviewDto>
{
    public async Task<ReviewDto> Handle(CreateReviewCommand c, CancellationToken ct)
    {
        if (await repo.ExistsAsync(c.ProductId, c.UserId, ct))
            throw new DuplicateException($"User '{c.UserId}' has already reviewed product {c.ProductId}");
        var review = Review.Create(c.ProductId, c.ProductName, new Author(c.UserId, c.DisplayName), new Rating(c.Rating), c.Text);
        await repo.AddAsync(review, ct);
        return mapper.Map<ReviewDto>(review);
    }
}

// ---------- Update ----------
public record UpdateReviewCommand(string Id, int Rating, string Text, int ExpectedVersion) : IRequest<ReviewDto>;

public class UpdateReviewValidator : AbstractValidator<UpdateReviewCommand>
{
    public UpdateReviewValidator()
    {
        RuleFor(x => x.Id).NotEmpty().Length(24);
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(Review.MaxTextLength);
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
    }
}

public class UpdateReviewHandler(IReviewRepository repo, IMapper mapper) : IRequestHandler<UpdateReviewCommand, ReviewDto>
{
    public async Task<ReviewDto> Handle(UpdateReviewCommand c, CancellationToken ct)
    {
        var review = await repo.GetByIdAsync(c.Id, ct) ?? throw new NotFoundException(nameof(Review), c.Id);
        if (review.Version != c.ExpectedVersion) throw new ConcurrencyException(nameof(Review), c.Id);
        review.Edit(new Rating(c.Rating), c.Text);
        await repo.UpdateAsync(review, c.ExpectedVersion, ct);
        return mapper.Map<ReviewDto>(review);
    }
}

// ---------- Add comment ----------
public record AddCommentCommand(string ReviewId, string UserId, string DisplayName, string Text) : IRequest<ReviewDto>;

public class AddCommentValidator : AbstractValidator<AddCommentCommand>
{
    public AddCommentValidator()
    {
        RuleFor(x => x.ReviewId).NotEmpty().Length(24);
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(Comment.MaxLength);
    }
}

public class AddCommentHandler(IReviewRepository repo, IMapper mapper) : IRequestHandler<AddCommentCommand, ReviewDto>
{
    public async Task<ReviewDto> Handle(AddCommentCommand c, CancellationToken ct)
    {
        var review = await repo.GetByIdAsync(c.ReviewId, ct) ?? throw new NotFoundException(nameof(Review), c.ReviewId);
        var version = review.Version;
        review.AddComment(new Author(c.UserId, c.DisplayName), c.Text);
        await repo.UpdateAsync(review, version, ct);
        return mapper.Map<ReviewDto>(review);
    }
}

// ---------- Delete ----------
public record DeleteReviewCommand(string Id) : IRequest;

public class DeleteReviewValidator : AbstractValidator<DeleteReviewCommand>
{
    public DeleteReviewValidator() => RuleFor(x => x.Id).NotEmpty().Length(24);
}

public class DeleteReviewHandler(IReviewRepository repo) : IRequestHandler<DeleteReviewCommand>
{
    public async Task Handle(DeleteReviewCommand c, CancellationToken ct)
    {
        if (!await repo.DeleteAsync(c.Id, ct)) throw new NotFoundException(nameof(Review), c.Id);
    }
}
