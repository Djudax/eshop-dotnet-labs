using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Orders.Api.Metrics;
using Orders.Bll.Dto;
using Orders.Bll.Services;

namespace Orders.Api.Controllers;

/// <summary>Тонкий контролер: жодного SQL і бізнес-правил — лише HTTP-контракт.</summary>
[ApiController]
[Route("api/orders")]
[Produces("application/json")]
public class OrdersController(IOrderService orders, OrderMetrics metrics) : ControllerBase
{
    [HttpGet("{id:long}")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDto>> GetById(long id, CancellationToken ct)
        => Ok(await orders.GetByIdAsync(id, ct));

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<OrderDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetByCustomer(
        [FromQuery] long customerId, [FromQuery] string? status, CancellationToken ct)
        => Ok(await orders.GetByCustomerAsync(customerId, status, ct));

    [HttpPost]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDto>> Create(CreateOrderDto input, CancellationToken ct)
    {
        // Тривалість записується для ВСІХ виконань (success/failure); лічильник — лише після успіху.
        var sw = Stopwatch.StartNew();
        metrics.OperationStarted();
        try
        {
            var created = await orders.CreateAsync(input, ct);
            metrics.RecordDuration("create", success: true, sw.Elapsed.TotalMilliseconds);
            metrics.OrderCreated(created.Status);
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

    /// <summary>Транзакційна бізнес-операція: статус + списання залишку.</summary>
    [HttpPost("{id:long}/confirm")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirm(long id, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        metrics.OperationStarted();
        try
        {
            await orders.ConfirmOrderAsync(id, ct);
            metrics.RecordDuration("confirm", success: true, sw.Elapsed.TotalMilliseconds);
            metrics.OrderConfirmed();
            return NoContent();
        }
        catch
        {
            metrics.RecordDuration("confirm", success: false, sw.Elapsed.TotalMilliseconds);
            throw;
        }
        finally
        {
            metrics.OperationFinished();
        }
    }

    [HttpPut("{id:long}/status")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(long id, ChangeStatusDto input, CancellationToken ct)
    {
        await orders.ChangeStatusAsync(id, input.Status, ct);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await orders.DeleteAsync(id, ct);
        return NoContent();
    }
}
