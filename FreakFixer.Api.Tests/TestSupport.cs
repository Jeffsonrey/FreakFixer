using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FreakFixer.Api.Tests;

// A clock the tests control, so "now" never drifts into the appointments being tested.
public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public static class ClinicTime
{
    // Tuesday 1 January 2030, 12:00 UTC: every test date below is in the future relative to this.
    public static readonly DateTimeOffset Now = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Monday = new(2030, 1, 7);
    public static readonly DateOnly Saturday = new(2030, 1, 5);

    // A clinic (Montréal) wall-clock time, converted to the UTC the API stores.
    public static DateTime At(DateOnly day, int hour, int minute = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), AppointmentService.ClinicTimeZone);
}

// A real SQLite database file with the clinic schema and demo catalog. Each test gets its own,
// so tests never see each other's appointments. Several contexts can open it at once, which the
// concurrency tests need (an in-memory database would be a single shared connection).
public sealed class TestDatabase : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"freakfixer-test-{Guid.NewGuid():N}.db");
    public FixedClock Clock { get; } = new(ClinicTime.Now);
    public string ConnectionString => $"Data Source={_path};Default Timeout=30";

    public TestDatabase()
    {
        using var db = NewContext();
        db.Database.EnsureCreated();
        CatalogSeed.EnsureSeededAsync(db).GetAwaiter().GetResult();
    }

    public ClinicDbContext NewContext() => new(new DbContextOptionsBuilder<ClinicDbContext>().UseSqlite(ConnectionString).Options);
    public AppointmentService NewService(ClinicDbContext db) => new(db, Clock, NullLogger<AppointmentService>.Instance);

    public int ServiceId(string name) { using var db = NewContext(); return db.Services.Single(x => x.Name == name).Id; }
    public int PractitionerId(string name) { using var db = NewContext(); return db.Practitioners.Single(x => x.Name == name).Id; }

    // Books through the real service, in a fresh context, like one API request.
    public async Task<(Appointment? Appointment, string? Error)> BookAsync(string clientId, int serviceId, int practitionerId, DateTime startUtc)
    {
        await using var db = NewContext();
        return await NewService(db).BookAsync(clientId, $"{clientId}@test", new BookAppointmentRequest(serviceId, practitionerId, startUtc), CancellationToken.None);
    }

    public async Task<AppointmentStatus> StatusOf(int id) { await using var db = NewContext(); return (await db.Appointments.SingleAsync(x => x.Id == id)).Status; }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { File.Delete(_path); } catch (IOException) { }
    }
}
