using Catalog.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Infrastructure;

/// <summary>
/// Глобальна обробка: доменні винятки → HTTP-статус у форматі ProblemDetails.
/// Кожен виняток логується рівно один раз — тут.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetails, IHostEnvironment env, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            EntityNotFoundException => (StatusCodes.Status404NotFound, "Resource not found"),
            ValidationException     => (StatusCodes.Status400BadRequest, "Validation failed"),
            ConflictException       => (StatusCodes.Status409Conflict, "Conflict"),
            DomainException         => (StatusCodes.Status409Conflict, "Business rule violated"),
            _                       => (StatusCodes.Status500InternalServerError, "Internal server error")
        };

        if (status >= 500) logger.LogError(ex, "Request {Path} failed", http.Request.Path);
        else logger.LogWarning("Request {Path} failed with {Status}: {Error}", http.Request.Path, status, ex.Message);

        http.Response.StatusCode = status;
        ProblemDetails problem = ex is ValidationException ve
            ? new ValidationProblemDetails(ve.Errors) { Status = status, Title = title }
            : new ProblemDetails
            {
                Status = status,
                Title = title,
                // Деталі 500-ї — лише в Development; у production — коротко й безпечно.
                Detail = status < 500 ? ex.Message : env.IsDevelopment() ? ex.ToString() : null
            };
        problem.Instance = http.Request.Path;

        return await problemDetails.TryWriteAsync(new() { HttpContext = http, Exception = ex, ProblemDetails = problem });
    }
}
