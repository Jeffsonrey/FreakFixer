using FreakFixer.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace FreakFixer.Api.Services;

public sealed record AccountInfo(string Id, string Email, IList<string> Roles);
public sealed record AccountResult(AccountInfo? Account, string? Error, bool LockedOut = false);

public interface IAccountService
{
    Task<AccountResult> RegisterAsync(string email, string password);
    Task<AccountResult> SignInAsync(string email, string password);
    Task<AccountResult> ExternalSignInAsync(string provider, string providerKey, string email);
    Task<ApplicationUser?> FindByEmailAsync(string email);
    Task SetRoleAsync(ApplicationUser user, string role, bool member);
}

// Accounts with ASP.NET Identity: passwords are hashed by Identity, repeated wrong passwords
// lock the account for a few minutes, and every new account is a Member.
public sealed class AccountService(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, ILogger<AccountService> logger) : IAccountService
{
    public const string Member = "Member", Admin = "Admin", Doctor = "Doctor";
    public static readonly string[] Roles = [Member, Admin, Doctor];

    public async Task<AccountResult> RegisterAsync(string email, string password)
    {
        var user = new ApplicationUser { UserName = email.Trim(), Email = email.Trim() };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) return new(null, string.Join(" ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Member);
        logger.LogInformation("Account {UserId} registered", user.Id);
        return new(await InfoAsync(user), null);
    }

    public async Task<AccountResult> SignInAsync(string email, string password)
    {
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null) return new(null, "Invalid email or password.");
        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            logger.LogWarning("Sign-in refused: account {UserId} is locked out", user.Id);
            return new(null, "Too many failed attempts. Try again in a few minutes.", LockedOut: true);
        }
        if (!result.Succeeded) return new(null, "Invalid email or password.");
        return new(await InfoAsync(user), null);
    }

    // Google/Facebook: the website has already checked the provider's answer. Find the account by
    // that provider login, else by email (and link it), else create a new Member account.
    public async Task<AccountResult> ExternalSignInAsync(string provider, string providerKey, string email)
    {
        var user = await users.FindByLoginAsync(provider, providerKey);
        if (user is null)
        {
            user = await users.FindByEmailAsync(email.Trim());
            if (user is null)
            {
                user = new ApplicationUser { UserName = email.Trim(), Email = email.Trim(), EmailConfirmed = true };
                var created = await users.CreateAsync(user);
                if (!created.Succeeded) return new(null, string.Join(" ", created.Errors.Select(e => e.Description)));
                await users.AddToRoleAsync(user, Member);
                logger.LogInformation("Account {UserId} registered with {Provider}", user.Id, provider);
            }
            var linked = await users.AddLoginAsync(user, new UserLoginInfo(provider, providerKey, provider));
            if (!linked.Succeeded) return new(null, string.Join(" ", linked.Errors.Select(e => e.Description)));
        }
        if (await users.IsLockedOutAsync(user)) return new(null, "This account is locked. Try again in a few minutes.", LockedOut: true);
        return new(await InfoAsync(user), null);
    }

    public Task<ApplicationUser?> FindByEmailAsync(string email) => users.FindByEmailAsync(email.Trim());

    public async Task SetRoleAsync(ApplicationUser user, string role, bool member)
    {
        var has = await users.IsInRoleAsync(user, role);
        if (member && !has) await users.AddToRoleAsync(user, role);
        if (!member && has) await users.RemoveFromRoleAsync(user, role);
    }

    private async Task<AccountInfo> InfoAsync(ApplicationUser user) => new(user.Id, user.Email!, await users.GetRolesAsync(user));
}
