using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using FreakFixer.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using static FreakFixer.Api.Tests.ClinicTime;

namespace FreakFixer.Api.Tests;

// Runs the real API (routing, JWT checks, roles, controllers) in memory against a test database.
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-only-signing-key-that-is-long-enough-for-hs256";
    public TestDatabase Database { get; } = new();
    // Accounts get their own SQLite file (EnsureCreated only builds one context's tables per database).
    private readonly string _accountsPath = Path.Combine(Path.GetTempPath(), $"freakfixer-accounts-{Guid.NewGuid():N}.db");

    static ApiFactory()
    {
        // Read by Program.cs before the test host can add its own settings.
        Environment.SetEnvironmentVariable("Jwt__SigningKey", SigningKey);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<ClinicDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ClinicDbContext>>();
            services.AddDbContext<ClinicDbContext>(o => o.UseSqlite(Database.ConnectionString));
            services.RemoveAll<DbContextOptions<AccountDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AccountDbContext>>();
            services.AddDbContext<AccountDbContext>(o => o.UseSqlite($"Data Source={_accountsPath};Default Timeout=30"));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Database.Clock);
        });
    }

    // A token like the one the website signs for a signed-in user.
    public static string Token(string userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Email, $"{userId}@test") };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256);
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("FreakFixer.Web", "FreakFixer.Api", claims, expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: credentials));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Database.Dispose();
            try { File.Delete(_accountsPath); } catch (IOException) { }
        }
    }
}

// FR-11 (401/403 on direct calls), validation, and FR-4 over real HTTP requests.
public sealed class ApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;
    public ApiTests(ApiFactory factory) => _factory = factory;

    private HttpClient Client(string? userId = null, params string[] roles)
    {
        var client = _factory.CreateClient();
        if (userId is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiFactory.Token(userId, roles));
        return client;
    }

    [Fact]
    public async Task The_catalog_is_public_and_searchable()
    {
        var response = await Client().GetAsync("/api/catalog/services?search=peel");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var services = await response.Content.ReadFromJsonAsync<List<ServiceDto>>();
        Assert.Equal("Chemical peel", Assert.Single(services!).Name);
    }

    [Fact]
    public async Task Invalid_catalog_filters_return_400_with_a_message()
    {
        var response = await Client().GetAsync("/api/catalog/services?maxPrice=-5");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Maximum price must be zero or greater.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Searching_by_a_past_date_returns_400_and_a_future_date_returns_free_times()
    {
        var past = await Client().GetAsync("/api/catalog/services?date=2029-12-31");
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        Assert.Contains("Choose today or a later date.", await past.Content.ReadAsStringAsync());

        var monday = await Client().GetFromJsonAsync<List<JsonElement>>($"/api/catalog/services?date={Monday:yyyy-MM-dd}");
        Assert.NotEmpty(monday!);
        Assert.All(monday!, x => Assert.True(x.GetProperty("freeTimes").GetInt32() > 0));
    }

    [Fact]
    public async Task Appointments_without_a_token_return_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().GetAsync("/api/appointments/mine")).StatusCode);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_returns_401()
    {
        var client = _factory.CreateClient();
        var forged = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("FreakFixer.Web", "FreakFixer.Api", [new Claim(ClaimTypes.Role, "Admin")],
            expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(new string('x', 64))), SecurityAlgorithms.HmacSha256)));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", forged);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/appointments/admin/all")).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/appointments/admin/all")]
    [InlineData("POST", "/api/appointments/1/approve")]
    [InlineData("GET", "/api/admin/services")]
    [InlineData("GET", "/api/admin/practitioners")]
    [InlineData("POST", "/api/auth/login")]
    [InlineData("GET", "/api/internal/data-protection-keys")]
    public async Task Members_get_403_on_admin_endpoints(string method, string path)
    {
        var response = await Client("member-403", "Member").SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admins_can_list_all_appointments()
    {
        Assert.Equal(HttpStatusCode.OK, (await Client("admin", "Admin").GetAsync("/api/appointments/admin/all")).StatusCode);
    }

    [Fact]
    public async Task Booking_with_an_invalid_service_id_returns_400()
    {
        var response = await Client("member-400", "Member").PostAsJsonAsync("/api/appointments", new { serviceId = 0, practitionerId = 1, startUtc = At(Monday, 9) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Choose a service.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Two_simultaneous_HTTP_bookings_for_one_slot_give_one_201_and_one_409()
    {
        var service = _factory.Database.ServiceId("Follow-up consultation");
        var practitioner = _factory.Database.PractitionerId("Dr. Samira Patel");
        var body = new { serviceId = service, practitionerId = practitioner, startUtc = At(Monday.AddDays(2), 11) };
        var alice = Client("race-alice", "Member");
        var ben = Client("race-ben", "Member");

        var responses = await Task.WhenAll(alice.PostAsJsonAsync("/api/appointments", body), ben.PostAsJsonAsync("/api/appointments", body));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        var loser = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("message", await loser.Content.ReadAsStringAsync());
    }

    private sealed record ServiceDto(int Id, string Name);
}
