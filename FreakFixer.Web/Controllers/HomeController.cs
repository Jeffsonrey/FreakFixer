using System.Diagnostics;
using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

public sealed class HomeController(ClinicApiClient api) : Controller
{
    // GET /?Search=lift&CategoryId=3&MaxPrice=9000&Date=2026-12-14: the filters are sent to the API,
    // which searches the database (and, for a date, keeps only services with a free time that day).
    public async Task<IActionResult> Index([FromQuery] CatalogViewModel model, CancellationToken ct)
    {
        model.Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ClinicClock.TimeZone));
        if (model.Date < model.Today) ModelState.AddModelError(nameof(model.Date), "Choose today or a later date.");
        else if (model.Date > model.Today.AddYears(1)) ModelState.AddModelError(nameof(model.Date), "Choose a date within the next year.");
        model.Categories = await api.GetCategories(ct);
        model.Services = ModelState.IsValid ? await api.SearchServices(model.Search, model.CategoryId, model.MaxPrice, model.MaxDuration, model.Date, ct) : await api.GetServices(ct);
        return View(model);
    }
    public IActionResult Privacy() => View();
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
