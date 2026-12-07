using System.ComponentModel.DataAnnotations;
using FreakFixer.Web.Services;

namespace FreakFixer.Web.Models;

public sealed class RegisterViewModel
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Required, DataType(DataType.Password), Compare(nameof(Password))] public string ConfirmPassword { get; set; } = "";
}

public sealed class LoginViewModel
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed record ServiceCard(int Id, string Name, string? Description, int DurationMinutes, decimal Price, int CategoryId, string Category, bool IsActive);
public sealed record PractitionerOption(int Id, string Name, string Specialty);
public sealed record AppointmentCard(int Id, string Service, string Practitioner, DateTime StartUtc, DateTime EndUtc, string Status, string ClientEmail);
public sealed record PractitionerAccountCard(int Id, string Name, string Specialty, bool IsActive, string? AccountEmail);
public sealed record ScheduleItem(int Id, string Service, DateTime StartUtc, DateTime EndUtc, string Status, string ClientEmail);
public sealed record DoctorSchedule(string Practitioner, string Specialty, List<ScheduleItem> Appointments);
public sealed class BookingViewModel
{
    public int ServiceId { get; set; }
    public int PractitionerId { get; set; }
    [Required] public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
    public List<ServiceCard> Services { get; set; } = [];
    public List<PractitionerOption> Practitioners { get; set; } = [];
    public List<DateTime> SlotsUtc { get; set; } = [];
    public DateTime? SelectedStartUtc { get; set; }
}

public sealed class ServiceEditorViewModel
{
    public int? Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    [Range(15, 480)] public int DurationMinutes { get; set; } = 30;
    [Range(0, 1000000)] public decimal Price { get; set; }
    [Range(1, int.MaxValue)] public int CategoryId { get; set; }
    public bool IsActive { get; set; } = true;
    public List<ClinicApiClient.CategoryOption> Categories { get; set; } = [];
}
