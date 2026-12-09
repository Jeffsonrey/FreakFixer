using FreakFixer.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace FreakFixer.Api.Data;

public sealed class ClinicDbContext(DbContextOptions<ClinicDbContext> options) : DbContext(options)
{
    public DbSet<ServiceCategory> Categories => Set<ServiceCategory>();
    public DbSet<ClinicService> Services => Set<ClinicService>();
    public DbSet<Practitioner> Practitioners => Set<Practitioner>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    private const string SlotHoldingFilter = "[Status] IN (0, 3)";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ServiceCategory>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<ClinicService>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<ClinicService>().Property(x => x.Price).HasPrecision(10, 2);
        modelBuilder.Entity<ClinicService>().HasOne(x => x.Category).WithMany(x => x.Services).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Practitioner>().Property(x => x.UserId).HasMaxLength(450);
        modelBuilder.Entity<Practitioner>().Property(x => x.AccountEmail).HasMaxLength(256);
        modelBuilder.Entity<Practitioner>().HasIndex(x => x.UserId).IsUnique().HasFilter("[UserId] IS NOT NULL");
        // Last line of defence against double-booking: the database itself refuses a second appointment
        // that holds the same start time. Only pending (3) and booked (0) appointments hold a slot, so a
        // cancelled or rejected one doesn't stop the time being booked again.
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.PractitionerId, x.StartUtc }).IsUnique().HasFilter(SlotHoldingFilter);
        modelBuilder.Entity<Appointment>().HasIndex(x => new { x.ClientId, x.StartUtc }).IsUnique().HasFilter(SlotHoldingFilter);
        modelBuilder.Entity<Appointment>().HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Appointment>().HasOne(x => x.Practitioner).WithMany().HasForeignKey(x => x.PractitionerId).OnDelete(DeleteBehavior.Restrict);
        base.OnModelCreating(modelBuilder);
    }
}
