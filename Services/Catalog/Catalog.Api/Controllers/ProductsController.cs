using System.Diagnostics;
using System.Text.Json;
using Catalog.Api.Metrics;
using Catalog.Bll.Dto;
using Catalog.Bll.Services;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("api/products")]
[Produces("application/json")]
public class ProductsController(IProductService service, CatalogMetrics metrics) : ControllerBase
{
    /// <summary>Каталог з пагінацією/фільтрацією/сортуванням (виконуються в SQL). Метадані — у тілі та в X-Pagination.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ProductDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ProductDto>>> GetList(
        [FromQuery] ProductQuery query, [FromServices] IValidator<ProductQuery> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(query, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);

        var result = await service.GetListAsync(query, ct);
        Response.Headers["X-Pagination"] = JsonSerializer.Serialize(new
        {
            result.TotalCount, result.Page, result.PageSize, result.TotalPages, result.HasNext, result.HasPrevious
        });
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<ProductDetailsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDetailsDto>> GetById(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    [HttpGet("low-stock")]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetLowStock([FromQuery] int threshold = 5, CancellationToken ct = default)
        => Ok(await service.GetLowStockAsync(threshold, ct));

    [HttpGet("by-brand/{brandId:int}")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetByBrand(int brandId, CancellationToken ct)
        => Ok(await service.GetByBrandAsync(brandId, ct));

    [HttpPost]
    [ProducesResponseType<ProductDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> Create(
        CreateProductDto input, [FromServices] IValidator<CreateProductDto> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);

        var created = await MeasureAsync("create", () => service.CreateAsync(input, ct));
        metrics.ProductCreated();                                   // лічильник — одразу після успішної операції
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateProductDto input, [FromServices] IValidator<UpdateProductDto> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);
        await MeasureAsync("update", async () => { await service.UpdateAsync(id, input, ct); return true; });
        metrics.ProductUpdated("update");
        return NoContent();
    }

    [HttpPatch("{id:int}/price")]
    public async Task<ActionResult<ProductDto>> ChangePrice(int id, ChangePriceDto input, [FromServices] IValidator<ChangePriceDto> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);
        var product = await MeasureAsync("change_price", () => service.ChangePriceAsync(id, input.Price, ct));
        metrics.ProductUpdated("change_price");
        return Ok(product);
    }

    /// <summary>Списання залишку; недостатньо товару → 409 (DomainException).</summary>
    [HttpPost("{id:int}/stock/remove")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> RemoveStock(int id, StockChangeDto input, CancellationToken ct)
    {
        var product = await MeasureAsync("remove_stock", () => service.RemoveStockAsync(id, input.Quantity, ct));
        metrics.ProductUpdated("remove_stock");
        return Ok(product);
    }

    [HttpPost("{id:int}/stock/add")]
    public async Task<ActionResult<ProductDto>> AddStock(int id, StockChangeDto input, CancellationToken ct)
    {
        var product = await MeasureAsync("add_stock", () => service.AddStockAsync(id, input.Quantity, ct));
        metrics.ProductUpdated("add_stock");
        return Ok(product);
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await MeasureAsync("delete", async () => { await service.DeleteAsync(id, ct); return true; });
        metrics.ProductUpdated("delete");
        return NoContent();
    }

    /// <summary>Stopwatch: тривалість записується і для успішних, і для невдалих операцій (status = failure).</summary>
    private async Task<T> MeasureAsync<T>(string operation, Func<Task<T>> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await action();
            metrics.RecordDuration(operation, success: true, sw.Elapsed.TotalMilliseconds);
            return result;
        }
        catch
        {
            metrics.RecordDuration(operation, success: false, sw.Elapsed.TotalMilliseconds);
            throw;
        }
    }

    private ActionResult ToValidationProblem(ValidationResult result)
        => ValidationProblem(new ValidationProblemDetails(result.ToDictionary()));
}
