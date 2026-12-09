using FreakFixer.Api.Models;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Data;

// Accounts, roles and external (Google/Facebook) logins, plus the website's cookie-signing keys.
// The tables are the standard ASP.NET Identity ones (AspNetUsers, AspNetRoles, ...) and
// DataProtectionKeys. Only the API opens them; the website reaches them through api/auth.
public sealed class AccountDbContext(DbContextOptions<AccountDbContext> options) : IdentityDbContext<ApplicationUser>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
}
