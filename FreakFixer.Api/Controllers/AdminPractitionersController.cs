using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

// Admins link a practitioner to the account the practitioner signs in with (found by email).
// Linking gives that account the Doctor role; unlinking, or linking someone else, removes it.
[ApiController]
[Route("api/admin/practitioners")]
[Authorize(Roles = "Admin")]
public sealed class AdminPractitionersController(ClinicDbContext db, IAccountService accounts) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await db.Practitioners.AsNoTracking().OrderBy(x => x.Name)
        .Select(x => new { x.Id, x.Name, x.Specialty, x.IsActive, x.AccountEmail }).ToListAsync(ct));

    [HttpPut("{id:int}/account")]
    public async Task<IActionResult> Link(int id, PractitionerAccountRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email)) return BadRequest(new { message = "Enter the email of the account to link." });
        var practitioner = await db.Practitioners.FindAsync([id], ct);
        if (practitioner is null) return NotFound(new { message = "Practitioner was not found." });
        var user = await accounts.FindByEmailAsync(request.Email);
        if (user is null) return NotFound(new { message = $"No account uses {request.Email.Trim()}. Ask the practitioner to create an account first, then link it here." });
        var other = await db.Practitioners.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id && x.Id != id, ct);
        if (other is not null) return Conflict(new { message = $"That account is already linked to {other.Name}." });

        var previousEmail = practitioner.UserId != user.Id ? practitioner.AccountEmail : null;
        practitioner.UserId = user.Id;
        practitioner.AccountEmail = user.Email;
        await db.SaveChangesAsync(ct);
        await accounts.SetRoleAsync(user, AccountService.Doctor, member: true);
        if (previousEmail is not null && await accounts.FindByEmailAsync(previousEmail) is { } previous)
            await accounts.SetRoleAsync(previous, AccountService.Doctor, member: false);
        return NoContent();
    }

    [HttpDelete("{id:int}/account")]
    public async Task<IActionResult> Unlink(int id, CancellationToken ct)
    {
        var practitioner = await db.Practitioners.FindAsync([id], ct);
        if (practitioner is null) return NotFound(new { message = "Practitioner was not found." });
        var email = practitioner.AccountEmail;
        practitioner.UserId = null;
        practitioner.AccountEmail = null;
        await db.SaveChangesAsync(ct);
        if (email is not null && await accounts.FindByEmailAsync(email) is { } user)
            await accounts.SetRoleAsync(user, AccountService.Doctor, member: false);
        return NoContent();
    }
}
