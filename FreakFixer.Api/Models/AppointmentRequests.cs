using System.ComponentModel.DataAnnotations;

namespace FreakFixer.Api.Models;

public sealed record BookAppointmentRequest(
    [Range(1, int.MaxValue, ErrorMessage = "Choose a service.")] int ServiceId,
    [Range(1, int.MaxValue, ErrorMessage = "Choose a practitioner.")] int PractitionerId,
    DateTime StartUtc);
public sealed record ServiceWriteRequest(string Name, string? Description, int DurationMinutes, decimal Price, int CategoryId, bool IsActive);
public sealed record PractitionerAccountRequest(string UserId, string Email);
public sealed record AppointmentResponse(int Id, string Service, string Practitioner, DateTime StartUtc, DateTime EndUtc, string Status, string ClientEmail, int PractitionerId);
