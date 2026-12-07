using System.Security.Claims;
using FreakFixer.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

// A signed-in doctor's own appointments: those booked with the practitioner linked to their account.
[ApiController]
[Route("api/schedule")]
[Authorize(Roles = "Doctor")]
public sealed class ScheduleController(ClinicDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var practitioner = await db.Practitioners.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (practitioner is null) return NotFound(new { message = "Your account is not linked to a practitioner yet. Ask a clinic admin to link it." });
        var appointments = await db.Appointments.AsNoTracking().Include(x => x.Service)
            .Where(x => x.PractitionerId == practitioner.Id).OrderBy(x => x.StartUtc)
            .Select(x => new { x.Id, Service = x.Service!.Name, x.StartUtc, x.EndUtc, Status = x.Status.ToString(), x.ClientEmail })
            .ToListAsync(ct);
        return Ok(new { Practitioner = practitioner.Name, practitioner.Specialty, Appointments = appointments });
    }
}
