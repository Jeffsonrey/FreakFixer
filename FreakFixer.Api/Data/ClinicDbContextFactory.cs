using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FreakFixer.Api.Data;

public sealed class ClinicDbContextFactory : IDesignTimeDbContextFactory<ClinicDbContext>
{
    public ClinicDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ClinicDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=FreakFixerClinic;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new ClinicDbContext(options);
    }
}
