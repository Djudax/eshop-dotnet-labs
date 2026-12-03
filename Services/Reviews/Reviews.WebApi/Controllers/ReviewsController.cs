using MediatR;
using Microsoft.AspNetCore.Mvc;
using Reviews.Application.Commands;
using Reviews.Application.Common;
using Reviews.Application.Queries;

namespace Reviews.WebApi.Controllers;

public record UpdateReviewRequest(int Rating, string Text, int ExpectedVersion);
public record AddCommentRequest(string UserId, string DisplayName, string Text);

/// <summary>Тонкий контролер: лише ISender (MediatR), жодної бізнес-логіки й доступу до БД.</summary>
[ApiController]
[Route("api/reviews")]
[Produces("application/json")]
public class ReviewsController(ISender sender, Reviews.WebApi.Metrics.ReviewMetrics metrics) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<ReviewDto>>(200)]
    [ProducesResponseType<ValidationProblemDetails>(400)]
    public async Task<ActionResult<PagedResult<ReviewDto>>> GetList([FromQuery] GetReviewsQuery query, CancellationToken ct)
        => Ok(await sender.Send(query, ct));

    [HttpGet("{id}")]
    [ProducesResponseType<ReviewDto>(200)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<ReviewDto>> GetById(string id, CancellationToken ct)
        => Ok(await sender.Send(new GetReviewByIdQuery(id), ct));

    [HttpPost]
    [ProducesResponseType<ReviewDto>(201)]
    [ProducesResponseType<ValidationProblemDetails>(400)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<ActionResult<ReviewDto>> Create(CreateReviewCommand command, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        metrics.OperationStarted();
        try
        {
            var created = await sender.Send(command, ct);
            metrics.RecordDuration("create", success: true, sw.Elapsed.TotalMilliseconds);
            metrics.ReviewCreated(created.Rating);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }
        catch
        {
            metrics.RecordDuration("create", success: false, sw.Elapsed.TotalMilliseconds);
            throw;
        }
        finally
        {
            metrics.OperationFinished();
        }
    }

    [HttpPut("{id}")]
    [ProducesResponseType<ReviewDto>(200)]
    [ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(409)]
    public async Task<ActionResult<ReviewDto>> Update(string id, UpdateReviewRequest body, CancellationToken ct)
        => Ok(await sender.Send(new UpdateReviewCommand(id, body.Rating, body.Text, body.ExpectedVersion), ct));

    [HttpPost("{id}/comments")]
    public async Task<ActionResult<ReviewDto>> AddComment(string id, AddCommentRequest body, CancellationToken ct)
        => Ok(await sender.Send(new AddCommentCommand(id, body.UserId, body.DisplayName, body.Text), ct));

    [HttpDelete("{id}")]
    [ProducesResponseType(204)]
    [ProducesResponseType<ProblemDetails>(404)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await sender.Send(new DeleteReviewCommand(id), ct);
        return NoContent();
    }
}
