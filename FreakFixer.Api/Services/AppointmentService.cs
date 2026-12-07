using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data;

namespace FreakFixer.Api.Services;

public sealed class AppointmentService(ClinicDbContext db)
{
    public async Task<(Appointment? Appointment, string? Error)> BookAsync(string clientId, string email, BookAppointmentRequest request, CancellationToken cancellationToken)
    {
        var service = await db.Services.SingleOrDefaultAsync(x => x.Id == request.ServiceId && x.IsActive, cancellationToken);
        var practitioner = await db.Practitioners.SingleOrDefaultAsync(x => x.Id == request.PractitionerId && x.IsActive, cancellationToken);
        if (service is null || practitioner is null) return (null, "Choose an active service and practitioner.");
        var start = DateTime.SpecifyKind(request.StartUtc, DateTimeKind.Utc);
        if (start <= DateTime.UtcNow) return (null, "Choose a future appointment time.");
        var clinicLocal = TimeZoneInfo.ConvertTimeFromUtc(start, ClinicTimeZone);
        var endLocal = clinicLocal.AddMinutes(service.DurationMinutes);
        if (clinicLocal.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || clinicLocal.TimeOfDay < TimeSpan.FromHours(9) || endLocal.TimeOfDay > TimeSpan.FromHours(17))
            return (null, "Appointments must fit within Monday to Friday, 9:00 AM to 5:00 PM (Montréal time).");

        // The retrying execution strategy (for Azure SQL) needs the transaction wrapped so a
        // dropped connection replays the whole check-and-insert, not just part of it.
        var strategy = db.Database.CreateExecutionStrategy();
        try
        {
            return await BookInTransactionAsync(strategy, clientId, email, service, practitioner, start, cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Two requests for the same slot at the same instant: the unique index let only one through.
            foreach (var entry in db.ChangeTracker.Entries<Appointment>().Where(x => x.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
            return (null, "That time was just booked by someone else. Choose another time.");
        }
    }

    private Task<(Appointment? Appointment, string? Error)> BookInTransactionAsync(IExecutionStrategy strategy, string clientId, string email,
        ClinicService service, Practitioner practitioner, DateTime start, CancellationToken cancellationToken) =>
        strategy.ExecuteAsync(async () =>
        {
            foreach (var entry in db.ChangeTracker.Entries<Appointment>().Where(x => x.State == EntityState.Added).ToList()) entry.State = EntityState.Detached;
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var end = start.AddMinutes(service.DurationMinutes);
            var conflict = await db.Appointments.AnyAsync(x => x.Status == AppointmentStatus.Booked &&
                (x.PractitionerId == practitioner.Id || x.ClientId == clientId) && start < x.EndUtc && end > x.StartUtc, cancellationToken);
            if (conflict) return ((Appointment?)null, (string?)"That time overlaps another appointment for you or the practitioner.");
            var appointment = new Appointment { ClientId = clientId, ClientEmail = email, ServiceId = service.Id, PractitionerId = practitioner.Id, StartUtc = start, EndUtc = end };
            db.Appointments.Add(appointment);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ((Appointment?)appointment, (string?)null);
        });

    public static TimeZoneInfo ClinicTimeZone
    {
        get
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("America/Toronto"); }
            catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); }
        }
    }
}
