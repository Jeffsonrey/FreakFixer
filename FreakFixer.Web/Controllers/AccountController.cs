using System.Security.Claims;
using FreakFixer.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FreakFixer.Web.Controllers;

public sealed class AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) : Controller
{
    [AllowAnonymous]
    public IActionResult Register() => View(new RegisterViewModel());

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = new ApplicationUser { UserName = model.Email, Email = model.Email };
        var result = await users.CreateAsync(user, model.Password);
        if (result.Succeeded)
        {
            await users.AddToRoleAsync(user, "Member");
            await signIn.SignInAsync(user, isPersistent: false);
            return RedirectToAction("Index", "Home");
        }
        foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
        return View(model);
    }

    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await users.FindByEmailAsync(model.Email);
        if (user is null || !await users.CheckPasswordAsync(user, model.Password))
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }
        await signIn.SignInAsync(user, model.RememberMe);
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
        await signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    public async Task<IActionResult> ExternalLogin(string provider, string? returnUrl = null)
    {
        if (provider is not ("Google" or "Facebook")) return BadRequest("Unsupported sign-in provider.");
        // A provider without configured keys is never registered; send the user back instead of throwing.
        var configured = await signIn.GetExternalAuthenticationSchemesAsync();
        if (!configured.Any(scheme => scheme.Name == provider)) return RedirectToAction(nameof(Login), new { externalError = true });
        var redirect = Url.Action(nameof(ExternalCallback), new { returnUrl })!;
        return Challenge(signIn.ConfigureExternalAuthenticationProperties(provider, redirect), provider);
    }

    [AllowAnonymous]
    public async Task<IActionResult> ExternalCallback(string? returnUrl = null, string? remoteError = null)
    {
        if (!string.IsNullOrWhiteSpace(remoteError)) return RedirectToAction(nameof(Login), new { externalError = true });
        var info = await signIn.GetExternalLoginInfoAsync();
        if (info is null) return RedirectToAction(nameof(Login), new { externalError = true });
        var result = await signIn.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);
        if (result.Succeeded) return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Home")!);

        var email = info.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email)) return RedirectToAction(nameof(Login), new { externalError = true });
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) return RedirectToAction(nameof(Login), new { externalError = true });
            await users.AddToRoleAsync(user, "Member");
        }
        var linked = await users.AddLoginAsync(user, info);
        if (!linked.Succeeded) return RedirectToAction(nameof(Login), new { externalError = true });
        await signIn.SignInAsync(user, isPersistent: false, info.LoginProvider);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Action("Index", "Home")!);
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();
}
