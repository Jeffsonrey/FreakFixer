namespace FreakFixer.Api.Models;

public sealed class ServiceCategory
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public List<ClinicService> Services { get; set; } = [];
}

public sealed class ClinicService
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
    public int CategoryId { get; set; }
    public ServiceCategory? Category { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Practitioner
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Specialty { get; set; }
    public bool IsActive { get; set; } = true;
    // The website user account this practitioner signs in with (Doctor role), if any.
    public string? UserId { get; set; }
    public string? AccountEmail { get; set; }
}

// The numbers are stored in the database, so new statuses go at the end.
// Pending = requested by a member, waiting for an admin; Booked = approved.
public enum AppointmentStatus { Booked, Cancelled, Completed, Pending, Rejected }

public sealed class Appointment
{
    public int Id { get; set; }
    public required string ClientId { get; set; }
    public required string ClientEmail { get; set; }
    public int PractitionerId { get; set; }
    public Practitioner? Practitioner { get; set; }
    public int ServiceId { get; set; }
    public ClinicService? Service { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Pending;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public static class AppointmentQueries
{
    // Pending and booked appointments both hold their time slot; cancelled and rejected ones free it.
    public static IQueryable<Appointment> HoldingSlot(this IQueryable<Appointment> query) =>
        query.Where(x => x.Status == AppointmentStatus.Booked || x.Status == AppointmentStatus.Pending);
}
