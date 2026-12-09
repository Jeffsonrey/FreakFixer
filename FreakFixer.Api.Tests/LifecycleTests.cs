using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using static FreakFixer.Api.Tests.ClinicTime;

namespace FreakFixer.Api.Tests;

// Cancellation rules and the admin approve/reject step (pending → booked or rejected).
public sealed class LifecycleTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly int _consultation, _morgan;

    public LifecycleTests()
    {
        _consultation = _db.ServiceId("Initial consultation");
        _morgan = _db.PractitionerId("Dr. Alex Morgan");
    }

    public void Dispose() => _db.Dispose();

    private async Task<int> Request(string client = "alice", int hour = 10) => (await _db.BookAsync(client, _consultation, _morgan, At(Monday, hour))).Appointment!.Id;

    private async Task<ChangeResult> Run(Func<AppointmentService, Task<ChangeResult>> action)
    {
        await using var db = _db.NewContext();
        return await action(_db.NewService(db));
    }

    [Fact]
    public async Task A_member_can_cancel_their_own_pending_request()
    {
        var id = await Request();
        var result = await Run(s => s.CancelAsync(id, "alice", isAdmin: false, CancellationToken.None));
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(AppointmentStatus.Cancelled, await _db.StatusOf(id));
    }

    [Fact]
    public async Task A_member_cannot_cancel_someone_else_s_appointment()
    {
        var id = await Request("alice");
        var result = await Run(s => s.CancelAsync(id, "ben", isAdmin: false, CancellationToken.None));
        Assert.Equal(ChangeOutcome.Forbidden, result.Outcome);
        Assert.Equal(AppointmentStatus.Pending, await _db.StatusOf(id));
    }

    [Fact]
    public async Task An_admin_can_cancel_anyone_s_appointment()
    {
        var id = await Request("alice");
        var result = await Run(s => s.CancelAsync(id, "admin", isAdmin: true, CancellationToken.None));
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
    }

    [Fact]
    public async Task Cancelling_twice_is_refused()
    {
        var id = await Request();
        await Run(s => s.CancelAsync(id, "alice", false, CancellationToken.None));
        var again = await Run(s => s.CancelAsync(id, "alice", false, CancellationToken.None));
        Assert.Equal(ChangeOutcome.InvalidState, again.Outcome);
    }

    [Fact]
    public async Task A_member_cannot_cancel_once_the_appointment_has_started()
    {
        var id = await Request();
        _db.Clock.Now = new DateTimeOffset(At(Monday, 10, 15), TimeSpan.Zero);
        var result = await Run(s => s.CancelAsync(id, "alice", false, CancellationToken.None));
        Assert.Equal(ChangeOutcome.InvalidState, result.Outcome);
    }

    [Fact]
    public async Task Cancelling_frees_the_slot_for_someone_else()
    {
        var id = await Request("alice");
        await Run(s => s.CancelAsync(id, "alice", false, CancellationToken.None));
        var (rebooked, error) = await _db.BookAsync("ben", _consultation, _morgan, At(Monday, 10));
        Assert.Null(error);
        Assert.NotNull(rebooked);
    }

    [Fact]
    public async Task Cancelling_an_unknown_appointment_reports_not_found()
    {
        var result = await Run(s => s.CancelAsync(9999, "alice", false, CancellationToken.None));
        Assert.Equal(ChangeOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task Approving_a_request_confirms_it()
    {
        var id = await Request();
        var result = await Run(s => s.ApproveAsync(id, CancellationToken.None));
        Assert.Equal(ChangeOutcome.Done, result.Outcome);
        Assert.Equal(AppointmentStatus.Booked, await _db.StatusOf(id));
    }

    [Fact]
    public async Task Rejecting_a_request_frees_the_slot()
    {
        var id = await Request("alice");
        await Run(s => s.RejectAsync(id, CancellationToken.None));
        Assert.Equal(AppointmentStatus.Rejected, await _db.StatusOf(id));
        var (_, error) = await _db.BookAsync("ben", _consultation, _morgan, At(Monday, 10));
        Assert.Null(error);
    }

    [Fact]
    public async Task Only_pending_requests_can_be_approved_or_rejected()
    {
        var id = await Request();
        await Run(s => s.ApproveAsync(id, CancellationToken.None));
        Assert.Equal(ChangeOutcome.InvalidState, (await Run(s => s.ApproveAsync(id, CancellationToken.None))).Outcome);
        Assert.Equal(ChangeOutcome.InvalidState, (await Run(s => s.RejectAsync(id, CancellationToken.None))).Outcome);
    }
}
