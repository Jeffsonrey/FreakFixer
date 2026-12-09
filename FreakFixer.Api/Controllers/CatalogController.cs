using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Api.Controllers;

// Public, read-only: anyone can browse, search and filter the services.
[ApiController]
[Route("api/[controller]")]
public sealed class CatalogController(ICatalogService catalog) : ControllerBase
{
    [HttpGet("categories")]
    public async Task<IActionResult> Categories(CancellationToken ct) => Ok(await catalog.GetCategoriesAsync(ct));

    // GET api/catalog/services?search=lift&categoryId=3&maxPrice=9000&maxDuration=180
    [HttpGet("services")]
    public async Task<IActionResult> Services([FromQuery] string? search, [FromQuery] int? categoryId, [FromQuery] decimal? maxPrice, [FromQuery] int? maxDuration, CancellationToken ct)
    {
        if (search?.Length > 100) ModelState.AddModelError(nameof(search), "Search text can be at most 100 characters.");
        if (categoryId is < 1) ModelState.AddModelError(nameof(categoryId), "Choose a valid category.");
        if (maxPrice is < 0) ModelState.AddModelError(nameof(maxPrice), "Maximum price must be zero or greater.");
        if (maxDuration is < 1) ModelState.AddModelError(nameof(maxDuration), "Maximum duration must be at least 1 minute.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        return Ok(await catalog.SearchServicesAsync(new ServiceSearch(search, categoryId, maxPrice, maxDuration), ct));
    }

    [HttpGet("practitioners")]
    public async Task<IActionResult> Practitioners(CancellationToken ct) => Ok(await catalog.GetPractitionersAsync(ct));
}
