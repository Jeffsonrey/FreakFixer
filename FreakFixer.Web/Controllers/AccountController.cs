using System.Security.Claims;
using FreakFixer.Web.Models;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

// Sign-in without a database: passwords and accounts are checked by the API (api/auth), and the
// website keeps the answer (id, email, roles) in its encrypted sign-in cookie.
public sealed class AccountController(ClinicApiClient api, IAuthenticationSchemeProvider schemes) : Controller
{
    public const string ExternalScheme = "External";

    [AllowAnonymous]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        var (account, error) = await api.Register(model.Email, model.Password, ct);
        if (account is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "The account could not be created.");
            return View(model);
        }
        await SignInAsync(account, persistent: false);
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        var (account, error) = await api.Login(model.Email, model.Password, ct);
        if (account is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "Invalid email or password.");
            return View(model);
        }
        await SignInAsync(account, model.RememberMe);
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    // Opening /Account/Logout by its address (reload, back button, a bookmark) shows a
    // confirmation page instead of a 405; signing out itself still needs the POST below.
    [HttpGet, AllowAnonymous, ActionName(nameof(Logout))]
    public IActionResult ConfirmLogout() =>
        User.Identity?.IsAuthenticated == true ? View("Logout") : RedirectToAction("Index", "Home");

    [HttpPost, Authorize, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    public async Task<IActionResult> ExternalLogin(string provider, string? returnUrl = null)
    {
        if (provider is not ("Google" or "Facebook")) return BadRequest("Unsupported sign-in provider.");
        // A provider without configured keys is never registered; send the user back instead of throwing.
        if (await schemes.GetSchemeAsync(provider) is null) return RedirectToAction(nameof(Login), new { externalError = true });
        var properties = new AuthenticationProperties { RedirectUri = Url.Action(nameof(ExternalCallback), new { returnUrl }) };
        properties.Items["provider"] = provider;
        return Challenge(properties, provider);
    }

    // Google/Facebook send the user back here (through a short-lived "External" cookie). The API
    // finds or creates the matching account, then the user is signed in like after a password login.
    [AllowAnonymous]
    public async Task<IActionResult> ExternalCallback(string? returnUrl = null, string? remoteError = null, CancellationToken ct = default)
    {
        var external = await HttpContext.AuthenticateAsync(ExternalScheme);
        await HttpContext.SignOutAsync(ExternalScheme);
        if (!string.IsNullOrWhiteSpace(remoteError) || !external.Succeeded) return RedirectToAction(nameof(Login), new { externalError = true });
        var provider = external.Properties?.Items["provider"];
        var key = external.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = external.Principal.FindFirstValue(ClaimTypes.Email);
        if (provider is null || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(email)) return RedirectToAction(nameof(Login), new { externalError = true });

        var (account, _) = await api.ExternalLogin(provider, key, email, ct);
        if (account is null) return RedirectToAction(nameof(Login), new { externalError = true });
        await SignInAsync(account, persistent: false);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Home")!);
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    private Task SignInAsync(ClinicApiClient.AccountInfo account, bool persistent)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, account.Id), new(ClaimTypes.Name, account.Email), new(ClaimTypes.Email, account.Email) };
        claims.AddRange(account.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = persistent });
    }
}
