using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

// Admins give a practitioner a doctor login by linking an existing account (found by email).
// The API finds the account and adds or removes the Doctor role.
[Authorize(Roles = "Admin")]
public sealed class AdminPractitionersController(ClinicApiClient api) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await api.GetAdminPractitioners(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Link(int id, string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email)) return Done(false, "Enter the email of the account to link.");
        var result = await api.LinkPractitioner(id, email.Trim(), ct);
        return Done(result.Success, result.Success ? $"{email.Trim()} is linked. They'll see My schedule the next time they sign in." : result.Error);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlink(int id, CancellationToken ct)
    {
        var email = (await api.GetAdminPractitioners(ct)).FirstOrDefault(x => x.Id == id)?.AccountEmail;
        var result = await api.UnlinkPractitioner(id, ct);
        return Done(result.Success, result.Success ? (email is null ? "Nothing was linked." : $"{email} is no longer linked.") : result.Error);
    }

    private RedirectToActionResult Done(bool success, string? message)
    {
        TempData[success ? "Message" : "Error"] = message ?? "The request could not be completed.";
        return RedirectToAction(nameof(Index));
    }
}
