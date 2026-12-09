namespace FreakFixer.Web.Data;

// Accounts created on start-up when DemoUsers:Password is set: three members and a doctor.
// Link the doctor to "Dr. Alex Morgan" on the admin Practitioners page to show the My schedule page.
public static class DemoUsers
{
    public static readonly (string Email, string Role)[] Accounts =
    [
        ("alice@freakfixer.test", "Member"),
        ("ben@freakfixer.test", "Member"),
        ("chloe@freakfixer.test", "Member"),
        ("dr.morgan@freakfixer.test", "Doctor")
    ];
}
