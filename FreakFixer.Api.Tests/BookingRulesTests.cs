using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.EntityFrameworkCore;
using static FreakFixer.Api.Tests.ClinicTime;

namespace FreakFixer.Api.Tests;

// FR-4 and the booking rules: opening hours, no overlapping appointments, and conflict prevention
// that still holds when two requests arrive at the same moment.
public sealed class BookingRulesTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly int _consultation, _facelift, _morgan, _patel;

    public BookingRulesTests()
    {
        _consultation = _db.ServiceId("Initial consultation");   // 30 minutes
        _facelift = _db.ServiceId("Facelift");                   // 180 minutes
        _morgan = _db.PractitionerId("Dr. Alex Morgan");
        _patel = _db.PractitionerId("Dr. Samira Patel");
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Booking_a_free_slot_creates_a_pending_request()
    {
        var (appointment, error) = await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));
        Assert.Null(error);
        Assert.Equal(AppointmentStatus.Pending, appointment!.Status);
        Assert.Equal(At(Monday, 10).AddMinutes(30), appointment.EndUtc);
    }

    [Fact]
    public async Task A_time_in_the_past_is_refused()
    {
        var (_, error) = await _db.BookAsync("alice", _consultation, _morgan, Now.UtcDateTime.AddHours(-1));
        Assert.Equal("Choose a future appointment time.", error);
    }

    [Fact]
    public async Task Weekends_are_refused()
    {
        var (_, error) = await _db.BookAsync("alice", _consultation, _morgan, At(Saturday, 10));
        Assert.Contains("Monday to Friday", error);
    }

    [Fact]
    public async Task Starting_before_opening_is_refused()
    {
        var (_, error) = await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 8, 30));
        Assert.Contains("9:00 AM to 5:00 PM", error);
    }

    [Fact]
    public async Task Ending_after_closing_is_refused()
    {
        // A 3-hour facelift at 3 PM would end at 6 PM.
        var (_, error) = await _db.BookAsync("alice", _facelift, _morgan, At(Monday, 15));
        Assert.Contains("9:00 AM to 5:00 PM", error);
    }

    [Fact]
    public async Task An_archived_service_cannot_be_booked()
    {
        await using (var db = _db.NewContext())
        {
            (await db.Services.SingleAsync(x => x.Id == _consultation)).IsActive = false;
            await db.SaveChangesAsync();
        }
        var (_, error) = await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));
        Assert.Equal("Choose an active service and practitioner.", error);
    }

    [Fact]
    public async Task Overlapping_the_practitioner_s_appointment_is_refused()
    {
        await _db.BookAsync("alice", _facelift, _morgan, At(Monday, 10));            // 10:00–13:00
        var (appointment, error) = await _db.BookAsync("ben", _consultation, _morgan, At(Monday, 11));
        Assert.Null(appointment);
        Assert.Contains("overlaps", error);
    }

    [Fact]
    public async Task A_client_cannot_be_in_two_places_at_once()
    {
        await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));
        var (_, error) = await _db.BookAsync("alice", _consultation, _patel, At(Monday, 10));
        Assert.Contains("overlaps", error);
    }

    [Fact]
    public async Task Back_to_back_appointments_are_allowed()
    {
        await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));           // 10:00–10:30
        var (appointment, error) = await _db.BookAsync("ben", _consultation, _morgan, At(Monday, 10, 30));
        Assert.Null(error);
        Assert.NotNull(appointment);
    }

    [Fact]
    public async Task Different_practitioners_can_see_different_clients_at_the_same_time()
    {
        await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));
        var (_, error) = await _db.BookAsync("ben", _consultation, _patel, At(Monday, 10));
        Assert.Null(error);
    }

    [Fact]
    public async Task Availability_hides_times_held_by_a_pending_request()
    {
        await _db.BookAsync("alice", _consultation, _morgan, At(Monday, 10));
        await using var db = _db.NewContext();
        var slots = await _db.NewService(db).GetAvailabilityAsync(_consultation, _morgan, Monday, "ben", CancellationToken.None);
        Assert.DoesNotContain(At(Monday, 10), slots!);
        Assert.Contains(At(Monday, 10, 30), slots!);
        Assert.Equal(15, slots!.Count);   // 16 half-hour starts from 9:00 to 4:30, minus the held one
    }

    [Fact]
    public async Task The_database_itself_refuses_a_second_appointment_in_the_same_slot()
    {
        // Skips the service's overlap check entirely: the unique index is the last line of defence.
        await using var db = _db.NewContext();
        Appointment New(string client) => new() { ClientId = client, ClientEmail = client, ServiceId = _consultation, PractitionerId = _morgan,
            StartUtc = At(Monday, 10), EndUtc = At(Monday, 10, 30), Status = AppointmentStatus.Booked };
        db.Appointments.Add(New("alice"));
        await db.SaveChangesAsync();
        db.Appointments.Add(New("ben"));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_simultaneous_requests_for_the_same_slot_book_it_only_once()
    {
        // Ten clients press "Book" for the same practitioner and time at the same moment.
        var start = new ManualResetEventSlim();
        var attempts = Enumerable.Range(1, 10).Select(i => Task.Run(async () =>
        {
            start.Wait();
            return await _db.BookAsync($"client{i}", _consultation, _morgan, At(Monday, 14));
        })).ToList();
        start.Set();
        var results = await Task.WhenAll(attempts);

        Assert.Single(results, r => r.Appointment is not null);
        Assert.All(results.Where(r => r.Appointment is null), r => Assert.NotNull(r.Error));
        await using var db = _db.NewContext();
        Assert.Equal(1, await db.Appointments.CountAsync(x => x.PractitionerId == _morgan && x.StartUtc == At(Monday, 14)));
    }
}
