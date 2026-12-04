using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

[Authorize(Roles = "Admin")]
public sealed class AdminServicesController(ClinicApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Categories = await api.GetCategories(ct);
        return View(await api.GetAdminServices(ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(ServiceEditorViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Categories = await api.GetCategories(ct);
            ViewBag.Services = await api.GetAdminServices(ct);
            return View("Index", (List<ServiceCard>)ViewBag.Services);
        }
        var result = await api.SaveService(new ClinicApiClient.ServiceWrite(model.Name, model.Description, model.DurationMinutes, model.Price, model.CategoryId, model.IsActive), model.Id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Service saved." : result.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        var result = await api.ArchiveService(id, ct);
        TempData[result.Success ? "Message" : "Error"] = result.Success ? "Service archived." : result.Error;
        return RedirectToAction(nameof(Index));
    }
}
