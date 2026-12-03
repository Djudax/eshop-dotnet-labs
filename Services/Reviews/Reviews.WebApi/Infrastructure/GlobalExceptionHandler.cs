using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using Reviews.Domain.Exceptions;

namespace Reviews.WebApi.Infrastructure;

/// <summary>Винятки домену, FluentValidation і MongoDB → ProblemDetails. Логування — один раз тут.</summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, IHostEnvironment env, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            FluentValidation.ValidationException => (400, "Validation failed"),
            InvalidValueException => (400, "Invalid value"),
            NotFoundException => (404, "Resource not found"),
            ConcurrencyException => (409, "Concurrency conflict"),
            DuplicateException => (409, "Duplicate"),
            MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey } => (409, "Duplicate key"),
            DomainException => (409, "Business rule violated"),
            TimeoutException or MongoConnectionException => (503, "Database unavailable"),
            MongoException => (500, "Database error"),
            _ => (500, "Internal server error")
        };

        if (status >= 500) logger.LogError(ex, "Request {Path} failed", http.Request.Path);
        else logger.LogWarning("Request {Path} failed with {Status}: {Error}", http.Request.Path, status, ex.Message);

        http.Response.StatusCode = status;
        ProblemDetails problem = ex switch
        {
            FluentValidation.ValidationException ve => new ValidationProblemDetails(
                ve.Errors.GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
            InvalidValueException iv => new ValidationProblemDetails(new Dictionary<string, string[]> { [iv.Field] = [iv.Message] }),
            _ => new ProblemDetails { Detail = status < 500 ? ex.Message : env.IsDevelopment() ? ex.Message : null }
        };
        problem.Status = status;
        problem.Title = title;
        problem.Instance = http.Request.Path;
        return await problemDetails.TryWriteAsync(new() { HttpContext = http, Exception = ex, ProblemDetails = problem });
    }
}
