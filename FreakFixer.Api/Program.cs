using FreakFixer.Api.Data;
using FreakFixer.Api.Services;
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
builder.Services.AddDbContext<ClinicDbContext>(options => options.UseSqlServer(builder.Configuration.GetConnectionString("ClinicDatabase"), sql => sql.EnableRetryOnFailure()));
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
    if (!db.Database.IsSqlServer()) await db.Database.EnsureCreatedAsync();
    else if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup")) await DatabaseMigrationLock.ApplyMigrationsAsync(db.Database);
    await CatalogSeed.EnsureSeededAsync(db);
}
app.Run();

// Lets the integration tests start the API in memory (WebApplicationFactory<Program>).
public partial class Program;
