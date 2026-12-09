using FreakFixer.Api.Data;
using FreakFixer.Api.Models;
using FreakFixer.Api.Services;
using Microsoft.AspNetCore.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var jwtKey = builder.Configuration["Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Configure Jwt:SigningKey with a random value of at least 32 bytes using User Secrets or an environment variable.");

builder.Services.AddControllers();
builder.Services.AddOpenApi();
var connection = builder.Configuration.GetConnectionString("ClinicDatabase");
builder.Services.AddDbContext<ClinicDbContext>(options => options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
// Accounts (ASP.NET Identity) live in the same database, behind their own context. The API is the
// only project that opens the database; the website signs people in through api/auth.
builder.Services.AddDbContext<AccountDbContext>(options => options.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AccountDbContext>()
    .AddSignInManager();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<ICatalogService, CatalogService>();
// Application Insights: requests, SQL calls, exceptions and the booking log messages go to Azure
// when a connection string is configured (on Azure). Locally nothing is sent.
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddOpenTelemetry().UseAzureMonitor();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidateAudience = true, ValidAudience = builder.Configuration["Jwt:Audience"],
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30)
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// Schema, then the demo catalog. SQL Server uses the migrations; the tests' SQLite database is created directly.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ClinicDbContext>();
    var accountsDb = scope.ServiceProvider.GetRequiredService<AccountDbContext>();
    foreach (var database in new[] { db.Database, accountsDb.Database })
    {
        if (!database.IsSqlServer()) await database.EnsureCreatedAsync();
        else if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup")) await DatabaseMigrationLock.ApplyMigrationsAsync(database);
    }
    await CatalogSeed.EnsureSeededAsync(db);
    await AccountSeed.EnsureSeededAsync(scope.ServiceProvider, app.Configuration);
}
app.Run();

// Lets the integration tests start the API in memory (WebApplicationFactory<Program>).
public partial class Program;
