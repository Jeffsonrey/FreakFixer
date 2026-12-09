using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace FreakFixer.Api.Tests;

// Accounts live in the API: only the website (Service token) may register, sign in or store
// cookie keys; passwords are checked by ASP.NET Identity with lockout.
public sealed class AccountTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public AccountTests(ApiFactory factory) => _factory = factory;

    private sealed record Account(string Id, string Email, List<string> Roles);

    private HttpClient Client(string? userId, params string[] roles)
    {
        var client = _factory.CreateClient();
        if (userId is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.Token(userId, roles));
        return client;
    }

    private HttpClient Website() => Client("freakfixer-web", "Service");
    private static string NewEmail() => $"user-{Guid.NewGuid():N}@test.example";

    [Fact]
    public async Task Registering_creates_a_member_who_can_then_sign_in()
    {
        var email = NewEmail();
        var registered = await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        Assert.Equal(["Member"], (await registered.Content.ReadFromJsonAsync<Account>())!.Roles);

        var signedIn = await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rdOk" });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Equal(email, (await signedIn.Content.ReadFromJsonAsync<Account>())!.Email);
    }

    [Fact]
    public async Task A_wrong_password_returns_401_with_a_message()
    {
        var email = NewEmail();
        await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        var response = await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "WrongPass1" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("Invalid email or password.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var email = NewEmail();
        await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        for (var i = 0; i < 5; i++) await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "WrongPass1" });
        var correct = await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rdOk" });
        Assert.Equal(HttpStatusCode.Locked, correct.StatusCode);
    }

    [Fact]
    public async Task Registering_the_same_email_twice_returns_400()
    {
        var email = NewEmail();
        await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        var again = await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("is already taken", await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_weak_password_is_refused_by_validation()
    {
        var response = await Website().PostAsJsonAsync("/api/auth/register", new { email = NewEmail(), password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Account_endpoints_reject_calls_without_the_website_s_token()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(null).PostAsJsonAsync("/api/auth/login", new { email = "a@b.c", password = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client("admin", "Admin").PostAsJsonAsync("/api/auth/external", new { provider = "Google", providerKey = "1", email = "a@b.c" })).StatusCode);
    }

    [Fact]
    public async Task A_social_login_creates_one_member_account_and_finds_it_again()
    {
        var email = NewEmail();
        var body = new { provider = "Google", providerKey = Guid.NewGuid().ToString("N"), email };
        var first = await (await Website().PostAsJsonAsync("/api/auth/external", body)).Content.ReadFromJsonAsync<Account>();
        var second = await (await Website().PostAsJsonAsync("/api/auth/external", body)).Content.ReadFromJsonAsync<Account>();
        Assert.Equal(first!.Id, second!.Id);
        Assert.Equal(["Member"], first.Roles);
    }

    [Fact]
    public async Task Cookie_keys_can_be_stored_and_read_back_by_the_website()
    {
        var xml = $"<key id=\"{Guid.NewGuid()}\" />";
        Assert.Equal(HttpStatusCode.NoContent, (await Website().PostAsJsonAsync("/api/internal/data-protection-keys", new { friendlyName = "test", xml })).StatusCode);
        var keys = await Website().GetFromJsonAsync<List<KeyDto>>("/api/internal/data-protection-keys");
        Assert.Contains(keys!, k => k.Xml == xml);
    }

    [Fact]
    public async Task Linking_a_practitioner_by_email_makes_the_account_a_doctor()
    {
        var email = NewEmail();
        await Website().PostAsJsonAsync("/api/auth/register", new { email, password = "Passw0rdOk" });
        var practitioner = _factory.Database.PractitionerId("Taylor Bennett");
        var admin = Client("admin", "Admin");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/admin/practitioners/{practitioner}/account", new { email })).StatusCode);
        var roles = (await (await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rdOk" })).Content.ReadFromJsonAsync<Account>())!.Roles;
        Assert.Contains("Doctor", roles);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/practitioners/{practitioner}/account")).StatusCode);
        roles = (await (await Website().PostAsJsonAsync("/api/auth/login", new { email, password = "Passw0rdOk" })).Content.ReadFromJsonAsync<Account>())!.Roles;
        Assert.DoesNotContain("Doctor", roles);
    }

    [Fact]
    public async Task Linking_an_unknown_email_returns_404_with_a_message()
    {
        var response = await Client("admin", "Admin").PutAsJsonAsync($"/api/admin/practitioners/{_factory.Database.PractitionerId("Taylor Bennett")}/account", new { email = NewEmail() });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("No account uses", await response.Content.ReadAsStringAsync());
    }

    private sealed record KeyDto(string? FriendlyName, string Xml);
}
