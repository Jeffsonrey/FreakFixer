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
public sealed class AppointmentsController(ClinicDbContext db, AppointmentService booking) : ControllerBase
{
    [HttpGet("availability")]
    public async Task<IActionResult> Availability([FromQuery] int serviceId, [FromQuery] int practitionerId, [FromQuery] DateOnly date, CancellationToken ct)
    {
        var service = await db.Services.AsNoTracking().SingleOrDefaultAsync(x => x.Id == serviceId && x.IsActive, ct);
        if (service is null) return NotFound("Service was not found.");
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return Ok(Array.Empty<DateTime>());
        var tz = AppointmentService.ClinicTimeZone;
        var localStart = date.ToDateTime(TimeOnly.MinValue);
        var utcStart = TimeZoneInfo.ConvertTimeToUtc(localStart, tz);
        var utcEnd = TimeZoneInfo.ConvertTimeToUtc(localStart.AddDays(1), tz);
        var existing = await db.Appointments.AsNoTracking().Where(x => x.Status == AppointmentStatus.Booked &&
            (x.PractitionerId == practitionerId || x.ClientId == User.FindFirstValue(ClaimTypes.NameIdentifier)) && x.StartUtc < utcEnd && x.EndUtc > utcStart)
            .Select(x => new { x.StartUtc, x.EndUtc }).ToListAsync(ct);
        var slots = new List<DateTime>();
        for (var time = TimeSpan.FromHours(9); time + TimeSpan.FromMinutes(service.DurationMinutes) <= TimeSpan.FromHours(17); time += TimeSpan.FromMinutes(30))
        {
            var localSlot = date.ToDateTime(TimeOnly.FromTimeSpan(time));
            var start = TimeZoneInfo.ConvertTimeToUtc(localSlot, tz);
            var end = start.AddMinutes(service.DurationMinutes);
            if (start > DateTime.UtcNow && existing.All(x => start >= x.EndUtc || end <= x.StartUtc)) slots.Add(start);
        }
        return Ok(slots);
    }

    [HttpPost]
    public async Task<IActionResult> Book(BookAppointmentRequest request, CancellationToken ct)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "unknown";
        if (string.IsNullOrWhiteSpace(id)) return Unauthorized();
        var result = await booking.BookAsync(id, email, request, ct);
        if (result.Error is not null) return Conflict(new { message = result.Error });
        return CreatedAtAction(nameof(Details), new { id = result.Appointment!.Id }, result.Appointment);
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var list = await Query().Where(x => x.ClientId == id).OrderBy(x => x.StartUtc).ToListAsync(ct);
        return Ok(list.Select(ToResponse));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var item = await Query().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        if (!User.IsInRole("Admin") && item.ClientId != User.FindFirstValue(ClaimTypes.NameIdentifier)) return Forbid();
        return Ok(ToResponse(item));
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var item = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return NotFound();
        if (!User.IsInRole("Admin") && item.ClientId != User.FindFirstValue(ClaimTypes.NameIdentifier)) return Forbid();
        if (item.Status != AppointmentStatus.Booked) return Conflict(new { message = "Only booked appointments can be cancelled." });
        item.Status = AppointmentStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("admin/all")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> All(CancellationToken ct) => Ok((await Query().OrderBy(x => x.StartUtc).ToListAsync(ct)).Select(ToResponse));

    private IQueryable<Appointment> Query() => db.Appointments.AsNoTracking().Include(x => x.Service).Include(x => x.Practitioner);
    private static AppointmentResponse ToResponse(Appointment x) => new(x.Id, x.Service!.Name, x.Practitioner!.Name, x.StartUtc, x.EndUtc, x.Status.ToString(), x.ClientEmail);
}
