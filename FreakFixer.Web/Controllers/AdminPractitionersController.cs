using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

// Admins give a practitioner a doctor login by linking an existing account (found by email).
// Linking adds the Doctor role; unlinking removes it.
[Authorize(Roles = "Admin")]
public sealed class AdminPractitionersController(ClinicApiClient api, UserManager<ApplicationUser> users) : Controller
{
    private const string DoctorRole = "Doctor";

    public async Task<IActionResult> Index(CancellationToken ct) => View(await api.GetAdminPractitioners(ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Link(int id, string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email)) return Done(false, "Enter the email of the account to link.");
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null) return Done(false, $"No account uses {email.Trim()}. Ask the practitioner to create an account first, then link it here.");

        var previous = (await api.GetAdminPractitioners(ct)).FirstOrDefault(x => x.Id == id)?.AccountEmail;
        var result = await api.LinkPractitioner(id, user.Id, user.Email!, ct);
        if (!result.Success) return Done(false, result.Error);

        if (!await users.IsInRoleAsync(user, DoctorRole)) await users.AddToRoleAsync(user, DoctorRole);
        if (previous is not null && !string.Equals(previous, user.Email, StringComparison.OrdinalIgnoreCase)) await RemoveDoctorRole(previous);
        return Done(true, $"{user.Email} is linked. They'll see My schedule the next time they sign in.");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlink(int id, CancellationToken ct)
    {
        var email = (await api.GetAdminPractitioners(ct)).FirstOrDefault(x => x.Id == id)?.AccountEmail;
        var result = await api.UnlinkPractitioner(id, ct);
        if (!result.Success) return Done(false, result.Error);
        if (email is not null) await RemoveDoctorRole(email);
        return Done(true, email is null ? "Nothing was linked." : $"{email} is no longer linked.");
    }

    private async Task RemoveDoctorRole(string email)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is not null && await users.IsInRoleAsync(user, DoctorRole)) await users.RemoveFromRoleAsync(user, DoctorRole);
    }

    private RedirectToActionResult Done(bool success, string? message)
    {
        TempData[success ? "Message" : "Error"] = message ?? "The request could not be completed.";
        return RedirectToAction(nameof(Index));
    }
}
