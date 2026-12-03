using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orders.Domain.Exceptions;

namespace Orders.Api.Infrastructure;

/// <summary>
/// Єдиний глобальний обробник: доменні винятки → HTTP-статус у форматі ProblemDetails (RFC 9457).
/// Ланцюжок: THROW 5000x у процедурі → SqlException → доменний виняток (DAL) → HTTP-статус.
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails, ILogger<DomainExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            NotFoundException         => (StatusCodes.Status404NotFound, "Resource not found"),
            BusinessConflictException => (StatusCodes.Status409Conflict, "Business rule conflict"),
            ValidationException       => (StatusCodes.Status400BadRequest, "Validation failed"),
            _                         => (StatusCodes.Status500InternalServerError, "Internal server error")
        };

        if (status >= 500) logger.LogError(ex, "Unhandled error on {Path}", http.Request.Path);
        else logger.LogWarning("Request {Path} failed: {Error}", http.Request.Path, ex.Message);

        http.Response.StatusCode = status;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status >= 500 ? null : ex.Message,       // raw-деталі 500 не віддаємо
            Instance = http.Request.Path
        };
        if (ex is ValidationException { Errors.Count: > 0 } ve)
            problem.Extensions["errors"] = ve.Errors;

        return await problemDetails.TryWriteAsync(new() { HttpContext = http, Exception = ex, ProblemDetails = problem });
    }
}
