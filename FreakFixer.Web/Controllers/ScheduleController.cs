using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

// "My schedule" for doctors: the appointments booked with the practitioner linked to their account.
[Authorize(Roles = "Doctor")]
public sealed class ScheduleController(ClinicApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var (schedule, error) = await api.GetSchedule(ct);
        ViewBag.Error = error;
        return View(schedule);
    }
}
