namespace FreakFixer.Web.Services;

// How each API status is shown on the pages.
public static class AppointmentStatusText
{
    public static string Label(string status) => status switch
    {
        "Pending" => "Waiting for approval",
        "Booked" => "Confirmed",
        "Rejected" => "Declined",
        _ => status
    };

    public static string CssClass(string status) => "status-" + status.ToLowerInvariant();
    public static bool CanCancel(string status) => status is "Pending" or "Booked";
}
