using System.Diagnostics;
using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

public sealed class HomeController(ClinicApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await api.GetServices(ct));
    public IActionResult Privacy() => View();
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
