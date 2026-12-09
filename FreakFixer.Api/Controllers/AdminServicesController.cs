using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

[ApiController]
[Route("api/admin/services")]
[Authorize(Roles = "Admin")]
public sealed class AdminServicesController(ClinicDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await db.Services.AsNoTracking().OrderBy(x => x.CategoryId).ThenBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, x.Description, x.DurationMinutes, x.Price, x.CategoryId, Category = x.Category!.Name, x.IsActive }).ToListAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Create(ServiceWriteRequest request, CancellationToken ct)
    {
        var error = await Validate(request);
        if (error is not null) return BadRequest(new { message = error });
        var service = new ClinicService { Name = request.Name.Trim(), Description = request.Description, DurationMinutes = request.DurationMinutes, Price = request.Price, CategoryId = request.CategoryId, IsActive = request.IsActive };
        db.Services.Add(service);
        await db.SaveChangesAsync(ct);
        return Created($"/api/admin/services/{service.Id}", service);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ServiceWriteRequest request, CancellationToken ct)
    {
        var service = await db.Services.FindAsync([id], ct);
        if (service is null) return NotFound();
        var error = await Validate(request);
        if (error is not null) return BadRequest(new { message = error });
        service.Name = request.Name.Trim(); service.Description = request.Description; service.DurationMinutes = request.DurationMinutes;
        service.Price = request.Price; service.CategoryId = request.CategoryId; service.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        var service = await db.Services.FindAsync([id], ct);
        if (service is null) return NotFound();
        service.IsActive = false;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<string?> Validate(ServiceWriteRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) return "A service name is required.";
        if (r.Name.Trim().Length > 100) return "The service name can be at most 100 characters.";
        if (r.Description?.Length > 500) return "The description can be at most 500 characters.";
        if (r.DurationMinutes is < 15 or > 480) return "Duration must be between 15 and 480 minutes.";
        if (r.Price < 0) return "Price must be zero or greater.";
        if (!await db.Categories.AnyAsync(x => x.Id == r.CategoryId, HttpContext.RequestAborted)) return "Choose a valid category.";
        return null;
    }
}
