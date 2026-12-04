using FreakFixer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Data;

public sealed class ClinicDbContext(DbContextOptions<ClinicDbContext> options) : DbContext(options)
{
    public DbSet<ServiceCategory> Categories => Set<ServiceCategory>();
    public DbSet<ClinicService> Services => Set<ClinicService>();
    public DbSet<Practitioner> Practitioners => Set<Practitioner>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ServiceCategory>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<ClinicService>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<ClinicService>().Property(x => x.Price).HasPrecision(10, 2);
        modelBuilder.Entity<ClinicService>().HasOne(x => x.Category).WithMany(x => x.Services).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.PractitionerId, x.StartUtc }).IsUnique();
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.ClientId, x.StartUtc }).IsUnique();
        modelBuilder.Entity<Appointment>().HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Appointment>().HasOne(x => x.Practitioner).WithMany().HasForeignKey(x => x.PractitionerId).OnDelete(DeleteBehavior.Restrict);
        base.OnModelCreating(modelBuilder);
    }
}
