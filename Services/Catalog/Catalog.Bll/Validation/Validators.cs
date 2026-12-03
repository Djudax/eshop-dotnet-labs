using Catalog.Bll.Dto;
using FluentValidation;

namespace Catalog.Bll.Validation;

// FluentValidation — лише правила, яких немає в DataAnnotations (без дублювання Required/StringLength).
public class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name must not be empty");
        RuleFor(x => x.Sku).NotEmpty().Matches("^[A-Z0-9-]+$").WithMessage("Sku may contain only A-Z, 0-9 and '-'");
        RuleFor(x => x.Price).GreaterThan(0).LessThanOrEqualTo(10_000_000).PrecisionScale(18, 2, true);
        RuleFor(x => x.BrandId).GreaterThan(0);
        RuleFor(x => x.InitialStock).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Manufacturer).MaximumLength(200);
        RuleForEach(x => x.CategoryIds).GreaterThan(0);
        RuleFor(x => x.CategoryIds)
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage("CategoryIds must be unique");
        RuleFor(x => x.Description)
            .NotEmpty().When(x => x.Manufacturer is not null)
            .WithMessage("Description is required when Manufacturer is set");
    }
}

public class UpdateProductDtoValidator : AbstractValidator<UpdateProductDto>
{
    public UpdateProductDtoValidator()
    {
        RuleFor(x => x.Name).NotEmpty();
        RuleFor(x => x.Price).GreaterThan(0).PrecisionScale(18, 2, true);
    }
}

public class ChangePriceDtoValidator : AbstractValidator<ChangePriceDto>
{
    public ChangePriceDtoValidator() => RuleFor(x => x.Price).GreaterThan(0).PrecisionScale(18, 2, true);
}

public class ProductQueryValidator : AbstractValidator<ProductQuery>
{
    private static readonly string[] SortFields = ["name", "price", "stock", "created"];

    public ProductQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, ProductQuery.MaxPageSize);
        RuleFor(x => x.SortBy).Must(s => SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage($"SortBy must be one of: {string.Join(", ", SortFields)}");
        RuleFor(x => x.SortDir).Must(s => s is "asc" or "desc").WithMessage("SortDir must be 'asc' or 'desc'");
        RuleFor(x => x.MaxPrice).GreaterThanOrEqualTo(x => x.MinPrice).When(x => x.MinPrice is not null && x.MaxPrice is not null);
    }
}
