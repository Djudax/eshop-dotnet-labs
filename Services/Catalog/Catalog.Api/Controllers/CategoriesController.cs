using Catalog.Bll.Dto;
using Catalog.Bll.Services;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("api/categories")]
[Produces("application/json")]
public class CategoriesController(ICategoryService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll(CancellationToken ct)
        => Ok(await service.GetAllAsync(ct));

    /// <summary>Explicit loading: категорія + окремий запит за її товарами.</summary>
    [HttpGet("{id:int}/products")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CategoryWithProductsDto>> GetWithProducts(int id, CancellationToken ct)
        => Ok(await service.GetWithProductsAsync(id, ct));

    /// <summary>M:N через ProductCategory.AddedAt — товари, додані в категорію за останні N днів.</summary>
    [HttpGet("{name}/recent")]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetRecent(string name, [FromQuery] int days = 30, CancellationToken ct = default)
        => Ok(await service.GetRecentlyAddedAsync(name, days, ct));

    [HttpGet("stats")]
    public async Task<ActionResult<IReadOnlyList<CategoryStatsDto>>> GetStats(CancellationToken ct)
        => Ok(await service.GetStatsAsync(ct));
}
