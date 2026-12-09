using FreakFixer.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FreakFixer.Api.Data;

public sealed class AccountDbContextFactory : IDesignTimeDbContextFactory<AccountDbContext>
{
    public AccountDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AccountDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=FreakFixerClinic;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new AccountDbContext(options);
    }
}
