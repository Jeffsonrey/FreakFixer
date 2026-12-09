using FreakFixer.Web.Controllers;
using FreakFixer.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;
using Azure.Monitor.OpenTelemetry.AspNetCore;

// The website has no database: everything (clinic data, accounts, its own cookie keys) goes
// through the API. It only keeps the signed-in user's id, email and roles in an encrypted cookie.
var builder = WebApplication.CreateBuilder(args);
var apiBaseUrl = new Uri(builder.Configuration["Api:BaseUrl"] ?? "https://localhost:7001/");

builder.Services.AddSingleton<JwtTokenFactory>();
builder.Services.AddHttpClient(ApiKeyRepository.ClientName, client => { client.BaseAddress = apiBaseUrl; client.Timeout = TimeSpan.FromSeconds(100); });
// Keys that sign login cookies and form tokens are kept by the API, so signing in keeps working
// across restarts, redeploys and multiple copies of the site (e.g. on Azure).
builder.Services.AddDataProtection().SetApplicationName("FreakFixer");
builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(services => new ConfigureOptions<KeyManagementOptions>(options =>
    options.XmlRepository = new ApiKeyRepository(services.GetRequiredService<IHttpClientFactory>(), services.GetRequiredService<JwtTokenFactory>(),
        services.GetRequiredService<ILogger<ApiKeyRepository>>())));

var auth = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
    })
    // Holds the Google/Facebook answer for a moment, until the API has matched it to an account.
    .AddCookie(AccountController.ExternalScheme, options => options.ExpireTimeSpan = TimeSpan.FromMinutes(10));

var googleId = builder.Configuration["Authentication:Google:ClientId"];
var googleSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleId) && !string.IsNullOrWhiteSpace(googleSecret)) auth.AddGoogle(options => { options.ClientId = googleId; options.ClientSecret = googleSecret; options.SignInScheme = AccountController.ExternalScheme; });
var facebookId = builder.Configuration["Authentication:Facebook:AppId"];
var facebookSecret = builder.Configuration["Authentication:Facebook:AppSecret"];
if (!string.IsNullOrWhiteSpace(facebookId) && !string.IsNullOrWhiteSpace(facebookSecret)) auth.AddOAuth("Facebook", options =>
{
    options.ClientId = facebookId;
    options.ClientSecret = facebookSecret;
    options.SignInScheme = AccountController.ExternalScheme;
    options.AuthorizationEndpoint = "https://www.facebook.com/dialog/oauth";
    options.TokenEndpoint = "https://graph.facebook.com/oauth/access_token";
    options.UserInformationEndpoint = "https://graph.facebook.com/me?fields=id,name,email";
    options.CallbackPath = "/signin-facebook";
    options.Scope.Add("email");
    options.ClaimActions.MapJsonKey(System.Security.Claims.ClaimTypes.NameIdentifier, "id");
    options.ClaimActions.MapJsonKey(System.Security.Claims.ClaimTypes.Name, "name");
    options.ClaimActions.MapJsonKey(System.Security.Claims.ClaimTypes.Email, "email");
    options.Events = new OAuthEvents
    {
        OnCreatingTicket = async context =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);
            using var response = await context.Backchannel.SendAsync(request, context.HttpContext.RequestAborted);
            response.EnsureSuccessStatusCode();
            using var user = JsonDocument.Parse(await response.Content.ReadAsStringAsync(context.HttpContext.RequestAborted));
            context.RunClaimActions(user.RootElement);
        }
    };
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<ClinicApiClient>(client => client.BaseAddress = apiBaseUrl);
builder.Services.AddControllersWithViews();
// Application Insights (only when a connection string is configured, i.e. on Azure).
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddOpenTelemetry().UseAzureMonitor();

var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });
app.UseHttpsRedirection(); app.UseStaticFiles(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();

app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();
