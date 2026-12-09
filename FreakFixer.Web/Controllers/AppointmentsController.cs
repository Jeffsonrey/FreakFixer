using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

[Authorize(Roles = "Member,Admin")]
public sealed class AppointmentsController(ClinicApiClient api) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Book(int? serviceId, DateOnly? date, CancellationToken ct)
    {
        var model = await NewBookingModel(ct);
        if (serviceId.HasValue) model.ServiceId = serviceId.Value;
        // Coming from the catalog's "Available on" filter: start on that day.
        if (date.HasValue && date.Value >= DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicClock.TimeZone))) model.Date = date.Value;
        if (model.Practitioners.Count > 0) model.PractitionerId = model.Practitioners[0].Id;
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(BookingViewModel model, string action, CancellationToken ct)
    {
        model.Services = await api.GetServices(ct);
        model.Practitioners = await api.GetPractitioners(ct);
        if (action == "slots")
        {
            // Without a service and a practitioner there is nothing to look up: say so instead of calling the API.
            if (model.ServiceId <= 0) ModelState.AddModelError(string.Empty, "Choose a service first.");
            else if (model.PractitionerId <= 0) ModelState.AddModelError(string.Empty, "Choose a practitioner first.");
            else model.SlotsUtc = await api.GetAvailability(model.ServiceId, model.PractitionerId, model.Date, ct);
            return View(model);
        }
        if (!model.SelectedStartUtc.HasValue) ModelState.AddModelError(nameof(model.SelectedStartUtc), "Select an available appointment time.");
        if (!ModelState.IsValid) return View(model);
        var result = await api.Book(model.ServiceId, model.PractitionerId, model.SelectedStartUtc!.Value, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The booking could not be completed.");
            if (model.ServiceId > 0 && model.PractitionerId > 0)
                model.SlotsUtc = await api.GetAvailability(model.ServiceId, model.PractitionerId, model.Date, ct);
            return View(model);
        }
        TempData["Message"] = "Your request was sent. The time is held for you until the clinic approves it.";
        return RedirectToAction(nameof(Mine));
    }

    public async Task<IActionResult> Mine(CancellationToken ct) => View(await api.GetMine(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var result = await api.Cancel(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Appointment cancelled." : result.Error;
        return RedirectToAction(nameof(Mine));
    }

    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Admin(CancellationToken ct) => View(await api.GetAll(ct));

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AdminCancel(int id, string? returnTo, CancellationToken ct)
    {
        var result = await api.Cancel(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Appointment cancelled." : result.Error;
        return Back(returnTo);
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, string? returnTo, CancellationToken ct)
    {
        var result = await api.Approve(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Appointment approved." : result.Error;
        return Back(returnTo);
    }

    [Authorize(Roles = "Admin"), HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? returnTo, CancellationToken ct)
    {
        var result = await api.Reject(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Request rejected; the time is free again." : result.Error;
        return Back(returnTo);
    }

    // Week calendar (Monday to Friday, Montréal time), optionally for one practitioner.
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Calendar(DateOnly? week, int? practitionerId, CancellationToken ct)
    {
        var day = week ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicClock.TimeZone));
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(monday.ToDateTime(TimeOnly.MinValue), ClinicClock.TimeZone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(5).ToDateTime(TimeOnly.MinValue), ClinicClock.TimeZone);
        return View(new CalendarViewModel
        {
            WeekStart = monday,
            PractitionerId = practitionerId,
            Practitioners = await api.GetPractitioners(ct),
            Appointments = (await api.GetRange(fromUtc, toUtc, practitionerId, ct)).Where(x => x.Status is "Pending" or "Booked").ToList()
        });
    }

    // Only local addresses, so the form can't be used to send someone to another site.
    private IActionResult Back(string? returnTo) => !string.IsNullOrEmpty(returnTo) && Url.IsLocalUrl(returnTo) ? LocalRedirect(returnTo) : RedirectToAction(nameof(Admin));

    private async Task<BookingViewModel> NewBookingModel(CancellationToken ct) => new()
    {
        Services = await api.GetServices(ct),
        Practitioners = await api.GetPractitioners(ct),
        Date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicClock.TimeZone).Date.AddDays(1))
    };
}
