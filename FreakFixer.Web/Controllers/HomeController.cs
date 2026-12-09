using System.Diagnostics;
using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

public sealed class HomeController(ClinicApiClient api) : Controller
{
    // GET /?Search=lift&CategoryId=3&MaxPrice=9000: the filters are sent to the API, which searches the database.
    public async Task<IActionResult> Index([FromQuery] CatalogViewModel model, CancellationToken ct)
    {
        model.Categories = await api.GetCategories(ct);
        model.Services = ModelState.IsValid ? await api.SearchServices(model.Search, model.CategoryId, model.MaxPrice, model.MaxDuration, ct) : await api.GetServices(ct);
        return View(model);
    }
    public IActionResult Privacy() => View();
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
