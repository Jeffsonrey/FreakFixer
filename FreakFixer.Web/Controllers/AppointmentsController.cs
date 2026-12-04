using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

[Authorize(Roles = "Member,Admin")]
public sealed class AppointmentsController(ClinicApiClient api) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Book(int? serviceId, CancellationToken ct)
    {
        var model = await NewBookingModel(ct);
        if (serviceId.HasValue) model.ServiceId = serviceId.Value;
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
            model.SlotsUtc = await api.GetAvailability(model.ServiceId, model.PractitionerId, model.Date, ct);
            return View(model);
        }
        if (!model.SelectedStartUtc.HasValue) ModelState.AddModelError(nameof(model.SelectedStartUtc), "Select an available appointment time.");
        if (!ModelState.IsValid) return View(model);
        var result = await api.Book(model.ServiceId, model.PractitionerId, model.SelectedStartUtc!.Value, ct);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Error ?? "The booking could not be completed.");
            model.SlotsUtc = await api.GetAvailability(model.ServiceId, model.PractitionerId, model.Date, ct);
            return View(model);
        }
        TempData["Message"] = "Your appointment is booked.";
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
    public async Task<IActionResult> AdminCancel(int id, CancellationToken ct)
    {
        var result = await api.Cancel(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Appointment cancelled." : result.Error;
        return RedirectToAction(nameof(Admin));
    }

    private async Task<BookingViewModel> NewBookingModel(CancellationToken ct) => new()
    {
        Services = await api.GetServices(ct),
        Practitioners = await api.GetPractitioners(ct),
        Date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicClock.TimeZone).Date.AddDays(1))
    };
}
