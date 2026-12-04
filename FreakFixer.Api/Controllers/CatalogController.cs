using FreakFixer.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class CatalogController(ClinicDbContext db) : ControllerBase
{
    [HttpGet("categories")]
    public async Task<IActionResult> Categories(CancellationToken ct) => Ok(await db.Categories.AsNoTracking().Select(x => new { x.Id, x.Name, x.Description }).ToListAsync(ct));

    [HttpGet("services")]
    public async Task<IActionResult> Services(CancellationToken ct) => Ok(await db.Services.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.CategoryId).ThenBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, x.Description, x.DurationMinutes, x.Price, x.CategoryId, Category = x.Category!.Name, x.IsActive }).ToListAsync(ct));

    [HttpGet("practitioners")]
    public async Task<IActionResult> Practitioners(CancellationToken ct) => Ok(await db.Practitioners.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, x.Specialty }).ToListAsync(ct));
}
