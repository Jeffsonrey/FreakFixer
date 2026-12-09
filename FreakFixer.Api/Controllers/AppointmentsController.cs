using System.Security.Claims;
using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Member,Admin")]
public sealed class AppointmentsController(ClinicDbContext db, IAppointmentService booking) : ControllerBase
{
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("availability")]
    public async Task<IActionResult> Availability([FromQuery] int serviceId, [FromQuery] int practitionerId, [FromQuery] DateOnly date, CancellationToken ct)
    {
        var slots = await booking.GetAvailabilityAsync(serviceId, practitionerId, date, UserId, ct);
        return slots is null ? NotFound(new { message = "Service was not found." }) : Ok(slots);
    }

    [HttpPost]
    public async Task<IActionResult> Book(BookAppointmentRequest request, CancellationToken ct)
    {
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "unknown";
        if (string.IsNullOrWhiteSpace(UserId)) return Unauthorized();
        var result = await booking.BookAsync(UserId, email, request, ct);
        if (result.Error is not null) return Conflict(new { message = result.Error });
        var created = await Query().SingleAsync(x => x.Id == result.Appointment!.Id, ct);
        return CreatedAtAction(nameof(Details), new { id = created.Id }, ToResponse(created));
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var list = await Query().Where(x => x.ClientId == UserId).OrderBy(x => x.StartUtc).ToListAsync(ct);
        return Ok(list.Select(ToResponse));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var item = await Query().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        if (!User.IsInRole("Admin") && item.ClientId != UserId) return Forbid();
        return Ok(ToResponse(item));
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct) => ToResult(await booking.CancelAsync(id, UserId, User.IsInRole("Admin"), ct));

    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct) => ToResult(await booking.ApproveAsync(id, ct));

    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reject(int id, CancellationToken ct) => ToResult(await booking.RejectAsync(id, ct));

    // GET api/appointments/admin/all?from=2026-12-07&to=2026-12-14&practitionerId=1&status=Pending (all optional; dates are UTC)
    [HttpGet("admin/all")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> All([FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? practitionerId, [FromQuery] AppointmentStatus? status, CancellationToken ct)
    {
        if (from.HasValue && to.HasValue && to <= from) return ValidationProblem(detail: "'to' must be after 'from'.");
        var query = Query();
        if (from.HasValue) query = query.Where(x => x.EndUtc > from.Value);
        if (to.HasValue) query = query.Where(x => x.StartUtc < to.Value);
        if (practitionerId.HasValue) query = query.Where(x => x.PractitionerId == practitionerId.Value);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        return Ok((await query.OrderBy(x => x.StartUtc).ToListAsync(ct)).Select(ToResponse));
    }

    private IActionResult ToResult(ChangeResult result) => result.Outcome switch
    {
        ChangeOutcome.Done => NoContent(),
        ChangeOutcome.NotFound => NotFound(new { message = result.Message }),
        ChangeOutcome.Forbidden => Forbid(),
        _ => Conflict(new { message = result.Message })
    };

    private IQueryable<Appointment> Query() => db.Appointments.AsNoTracking().Include(x => x.Service).Include(x => x.Practitioner);
    private static AppointmentResponse ToResponse(Appointment x) =>
        new(x.Id, x.Service!.Name, x.Practitioner!.Name, x.StartUtc, x.EndUtc, x.Status.ToString(), x.ClientEmail, x.PractitionerId);
}
