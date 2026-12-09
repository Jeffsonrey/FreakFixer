using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace FreakFixer.Api.Services;

public enum ChangeOutcome { Done, NotFound, Forbidden, InvalidState }
public sealed record ChangeResult(ChangeOutcome Outcome, string? Message = null)
{
    public static readonly ChangeResult Done = new(ChangeOutcome.Done);
    public static readonly ChangeResult NotFound = new(ChangeOutcome.NotFound, "Appointment was not found.");
    public static readonly ChangeResult Forbidden = new(ChangeOutcome.Forbidden, "You can only change your own appointments.");
}

public interface IAppointmentService
{
    Task<(Appointment? Appointment, string? Error)> BookAsync(string clientId, string email, BookAppointmentRequest request, CancellationToken cancellationToken);
    Task<List<DateTime>?> GetAvailabilityAsync(int serviceId, int practitionerId, DateOnly date, string? clientId, CancellationToken cancellationToken);
    Task<ChangeResult> CancelAsync(int id, string? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<ChangeResult> ApproveAsync(int id, CancellationToken cancellationToken);
    Task<ChangeResult> RejectAsync(int id, CancellationToken cancellationToken);
}

// The clinic's booking rules: opening hours, no overlaps, and the pending → booked/rejected → cancelled lifecycle.
public sealed class AppointmentService(ClinicDbContext db, TimeProvider clock, ILogger<AppointmentService> logger) : IAppointmentService
{
    public static readonly TimeSpan Opens = TimeSpan.FromHours(9), Closes = TimeSpan.FromHours(17);

    public async Task<(Appointment? Appointment, string? Error)> BookAsync(string clientId, string email, BookAppointmentRequest request, CancellationToken cancellationToken)
    {
        var service = await db.Services.SingleOrDefaultAsync(x => x.Id == request.ServiceId && x.IsActive, cancellationToken);
        var practitioner = await db.Practitioners.SingleOrDefaultAsync(x => x.Id == request.PractitionerId && x.IsActive, cancellationToken);
        if (service is null || practitioner is null) return (null, "Choose an active service and practitioner.");
        var start = DateTime.SpecifyKind(request.StartUtc, DateTimeKind.Utc);
        if (start <= clock.GetUtcNow().UtcDateTime) return (null, "Choose a future appointment time.");
        var clinicLocal = TimeZoneInfo.ConvertTimeFromUtc(start, ClinicTimeZone);
        var endLocal = clinicLocal.AddMinutes(service.DurationMinutes);
        if (clinicLocal.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || clinicLocal.TimeOfDay < Opens || endLocal.TimeOfDay > Closes || endLocal.Date != clinicLocal.Date)
            return (null, "Appointments must fit within Monday to Friday, 9:00 AM to 5:00 PM (Montréal time).");
        var end = start.AddMinutes(service.DurationMinutes);

        // The retrying execution strategy (for Azure SQL) needs the transaction wrapped so a
        // dropped connection replays the whole check-and-insert, not just part of it.
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            var result = await BookInTransactionAsync(strategy, clientId, email, service, practitioner, start, end, cancellationToken);
            if (result.Appointment is not null)
                logger.LogInformation("Appointment {AppointmentId} requested: service {ServiceId}, practitioner {PractitionerId}, starts {StartUtc:o}",
                    result.Appointment.Id, service.Id, practitioner.Id, start);
            else
                logger.LogWarning("Booking refused (overlap): practitioner {PractitionerId}, starts {StartUtc:o}", practitioner.Id, start);
            return result;
        }
        catch (DbUpdateException ex)
        {
            // Two requests for the same slot at the same instant: the unique index let only one through.
            DetachPendingInserts();
            if (!await OverlapExistsAsync(clientId, practitioner.Id, start, end, cancellationToken)) throw;
            logger.LogWarning(ex, "Booking refused by the database unique index (simultaneous request): practitioner {PractitionerId}, starts {StartUtc:o}", practitioner.Id, start);
            return (null, "That time was just booked by someone else. Choose another time.");
        }
    }

    private Task<(Appointment? Appointment, string? Error)> BookInTransactionAsync(IExecutionStrategy strategy, string clientId, string email,
        ClinicService service, Practitioner practitioner, DateTime start, DateTime end, CancellationToken cancellationToken) =>
        strategy.ExecuteAsync(async () =>
        {
            DetachPendingInserts();
            // Serializable: the overlap check and the insert act as one step, so another request can't
            // slip a booking in between them.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            if (await OverlapExistsAsync(clientId, practitioner.Id, start, end, cancellationToken))
                return ((Appointment?)null, (string?)"That time overlaps another appointment for you or the practitioner.");
            var appointment = new Appointment
            {
                ClientId = clientId, ClientEmail = email, ServiceId = service.Id, PractitionerId = practitioner.Id,
                StartUtc = start, EndUtc = end, Status = AppointmentStatus.Pending, CreatedUtc = clock.GetUtcNow().UtcDateTime
            };
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ((Appointment?)appointment, (string?)null);
        });

    private Task<bool> OverlapExistsAsync(string clientId, int practitionerId, DateTime start, DateTime end, CancellationToken cancellationToken) =>
        db.Appointments.HoldingSlot().AnyAsync(x => (x.PractitionerId == practitionerId || x.ClientId == clientId) && start < x.EndUtc && end > x.StartUtc, cancellationToken);

    private void DetachPendingInserts()
    {
        foreach (var entry in db.ChangeTracker.Entries<Appointment>().Where(x => x.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
    }

    public async Task<List<DateTime>?> GetAvailabilityAsync(int serviceId, int practitionerId, DateOnly date, string? clientId, CancellationToken cancellationToken)
    {
        var service = await db.Services.AsNoTracking().SingleOrDefaultAsync(x => x.Id == serviceId && x.IsActive, cancellationToken);
        if (service is null) return null;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return [];
        var localStart = date.ToDateTime(TimeOnly.MinValue);
        var utcStart = TimeZoneInfo.ConvertTimeToUtc(localStart, ClinicTimeZone);
        var utcEnd = TimeZoneInfo.ConvertTimeToUtc(localStart.AddDays(1), ClinicTimeZone);
        var existing = await db.Appointments.AsNoTracking().HoldingSlot()
            .Where(x => (x.PractitionerId == practitionerId || x.ClientId == clientId) && x.StartUtc < utcEnd && x.EndUtc > utcStart)
            .Select(x => new { x.StartUtc, x.EndUtc }).ToListAsync(cancellationToken);
        return FreeSlots(date, service.DurationMinutes, existing.Select(x => (x.StartUtc, x.EndUtc)).ToList(), clock.GetUtcNow().UtcDateTime);
    }

    // The start times (every 30 minutes, 9:00 to 17:00 Montréal time, weekdays, in the future) at
    // which an appointment of this length doesn't overlap any of the busy periods given.
    public static List<DateTime> FreeSlots(DateOnly date, int durationMinutes, IReadOnlyCollection<(DateTime StartUtc, DateTime EndUtc)> busy, DateTime nowUtc)
    {
        var slots = new List<DateTime>();
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return slots;
        for (var time = Opens; time + TimeSpan.FromMinutes(durationMinutes) <= Closes; time += TimeSpan.FromMinutes(30))
        {
            var start = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.FromTimeSpan(time)), ClinicTimeZone);
            var end = start.AddMinutes(durationMinutes);
            if (start > nowUtc && busy.All(x => start >= x.EndUtc || end <= x.StartUtc)) slots.Add(start);
        }
        return slots;
    }

    // Today's date at the clinic (Montréal time).
    public static DateOnly ClinicToday(TimeProvider clock) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, ClinicTimeZone));

    // Members can cancel their own pending or booked appointments; admins can cancel anyone's.
    public async Task<ChangeResult> CancelAsync(int id, string? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var item = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null) return ChangeResult.NotFound;
        if (!isAdmin && item.ClientId != userId) return ChangeResult.Forbidden;
        if (item.Status is not (AppointmentStatus.Pending or AppointmentStatus.Booked))
            return new(ChangeOutcome.InvalidState, "Only pending or booked appointments can be cancelled.");
        if (!isAdmin && item.StartUtc <= clock.GetUtcNow().UtcDateTime)
            return new(ChangeOutcome.InvalidState, "This appointment has already started and can no longer be cancelled.");
        item.Status = AppointmentStatus.Cancelled;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Appointment {AppointmentId} cancelled by {Actor}", id, isAdmin ? "admin" : "member");
        return ChangeResult.Done;
    }

    public Task<ChangeResult> ApproveAsync(int id, CancellationToken cancellationToken) => DecideAsync(id, AppointmentStatus.Booked, cancellationToken);
    public Task<ChangeResult> RejectAsync(int id, CancellationToken cancellationToken) => DecideAsync(id, AppointmentStatus.Rejected, cancellationToken);

    private async Task<ChangeResult> DecideAsync(int id, AppointmentStatus decision, CancellationToken cancellationToken)
    {
        var item = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null) return ChangeResult.NotFound;
        if (item.Status != AppointmentStatus.Pending) return new(ChangeOutcome.InvalidState, "Only pending requests can be approved or rejected.");
        item.Status = decision;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Appointment {AppointmentId} {Decision} by admin", id, decision == AppointmentStatus.Booked ? "approved" : "rejected");
        return ChangeResult.Done;
    }

    public static TimeZoneInfo ClinicTimeZone
    {
        get
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("America/Toronto"); }
            catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); }
        }
    }
}
