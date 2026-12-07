using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

// Admins link a practitioner to the website account the practitioner signs in with.
[ApiController]
[Route("api/admin/practitioners")]
[Authorize(Roles = "Admin")]
public sealed class AdminPractitionersController(ClinicDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await db.Practitioners.AsNoTracking().OrderBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, x.Specialty, x.IsActive, x.AccountEmail }).ToListAsync(ct));

    [HttpPut("{id:int}/account")]
    public async Task<IActionResult> Link(int id, PractitionerAccountRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserId) || string.IsNullOrWhiteSpace(request.Email)) return BadRequest(new { message = "An account is required." });
        var practitioner = await db.Practitioners.FindAsync([id], ct);
        if (practitioner is null) return NotFound(new { message = "Practitioner was not found." });
        var other = await db.Practitioners.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == request.UserId && x.Id != id, ct);
        if (other is not null) return Conflict(new { message = $"That account is already linked to {other.Name}." });
        practitioner.UserId = request.UserId;
        practitioner.AccountEmail = request.Email.Trim();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/account")]
    public async Task<IActionResult> Unlink(int id, CancellationToken ct)
    {
        var practitioner = await db.Practitioners.FindAsync([id], ct);
        if (practitioner is null) return NotFound(new { message = "Practitioner was not found." });
        practitioner.UserId = null;
        practitioner.AccountEmail = null;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
