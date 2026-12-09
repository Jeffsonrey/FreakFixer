using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Identity;

namespace FreakFixer.Api.Data;

// Roles, the first admin (BootstrapAdmin:Email/Password) and, when DemoUsers:Password is set,
// demo accounts. Passwords only ever come from configuration (.env locally, secrets on Azure).
public static class AccountSeed
{
    public static readonly (string Email, string Role)[] DemoAccounts =
    [
        ("alice@freakfixer.test", AccountService.Member),
        ("ben@freakfixer.test", AccountService.Member),
        ("chloe@freakfixer.test", AccountService.Member),
        ("dr.morgan@freakfixer.test", AccountService.Doctor)
    ];

    public static async Task EnsureSeededAsync(IServiceProvider services, IConfiguration configuration)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in AccountService.Roles)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        if (configuration["BootstrapAdmin:Email"] is { Length: > 0 } adminEmail && configuration["BootstrapAdmin:Password"] is { Length: > 0 } adminPassword)
            await EnsureUserAsync(users, adminEmail, adminPassword, AccountService.Admin);
        if (configuration["DemoUsers:Password"] is { Length: > 0 } demoPassword)
            foreach (var (email, role) in DemoAccounts) await EnsureUserAsync(users, email, demoPassword, role);
    }

    // Creates the account if it's missing and makes sure it has the role; never changes a password.
    private static async Task EnsureUserAsync(UserManager<ApplicationUser> users, string email, string password, string role)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded) throw new InvalidOperationException($"Could not create {email}: " + string.Join("; ", created.Errors.Select(x => x.Description)));
        }
        if (!await users.IsInRoleAsync(user, role)) await users.AddToRoleAsync(user, role);
    }
}
