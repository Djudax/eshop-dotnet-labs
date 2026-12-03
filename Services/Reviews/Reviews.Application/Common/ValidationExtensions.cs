using FluentValidation;

namespace Reviews.Application.Common;

public static class ValidationExtensions
{
    /// <summary>Рядок має бути коректним MongoDB ObjectId (24 hex-символи) — інакше 400 ще до обробника.</summary>
    public static IRuleBuilderOptions<T, string> MustBeObjectId<T>(this IRuleBuilder<T, string> rule)
        => rule.NotEmpty()
               .Matches("^[0-9a-fA-F]{24}$")
               .WithMessage("'{PropertyName}' must be a valid 24-character hex ObjectId");
}
