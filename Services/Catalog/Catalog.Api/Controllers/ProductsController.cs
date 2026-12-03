using System.Text.Json;
using Catalog.Bll.Dto;
using Catalog.Bll.Services;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("api/products")]
[Produces("application/json")]
public class ProductsController(IProductService service) : ControllerBase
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

        var created = await service.CreateAsync(input, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, UpdateProductDto input, [FromServices] IValidator<UpdateProductDto> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);
        await service.UpdateAsync(id, input, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/price")]
    public async Task<ActionResult<ProductDto>> ChangePrice(int id, ChangePriceDto input, [FromServices] IValidator<ChangePriceDto> validator, CancellationToken ct)
    {
        var validation = await validator.ValidateAsync(input, ct);
        if (!validation.IsValid) return ToValidationProblem(validation);
        return Ok(await service.ChangePriceAsync(id, input.Price, ct));
    }

    /// <summary>Списання залишку; недостатньо товару → 409 (DomainException).</summary>
    [HttpPost("{id:int}/stock/remove")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> RemoveStock(int id, StockChangeDto input, CancellationToken ct)
        => Ok(await service.RemoveStockAsync(id, input.Quantity, ct));

    [HttpPost("{id:int}/stock/add")]
    public async Task<ActionResult<ProductDto>> AddStock(int id, StockChangeDto input, CancellationToken ct)
        => Ok(await service.AddStockAsync(id, input.Quantity, ct));

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }

    private ActionResult ToValidationProblem(ValidationResult result)
        => ValidationProblem(new ValidationProblemDetails(result.ToDictionary()));
}
