using System.Net.Http.Headers;
using System.Net.Http.Json;
using FreakFixer.Web.Models;

namespace FreakFixer.Web.Services;

public sealed class ClinicApiClient(HttpClient http, IHttpContextAccessor context, JwtTokenFactory tokens)
{
    public sealed record ServiceWrite(string Name, string? Description, int DurationMinutes, decimal Price, int CategoryId, bool IsActive);
    public sealed record CategoryOption(int Id, string Name);
    public sealed record AccountInfo(string Id, string Email, List<string> Roles);
    private async Task<HttpRequestMessage> Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        var principal = context.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated == true) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.Create(principal));
        return request;
    }

    // Account calls are made by the website itself (a Service token), not on behalf of a user.
    private HttpRequestMessage ServiceRequest(HttpMethod method, string path, object body)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateService());
        return request;
    }

    private async Task<(AccountInfo? Account, string? Error)> AccountCall(string path, object body, CancellationToken ct)
    {
        using var request = ServiceRequest(HttpMethod.Post, path, body);
        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return (await response.Content.ReadFromJsonAsync<AccountInfo>(ct), null);
        return (null, await ReadError(response, ct));
    }

    public Task<(AccountInfo? Account, string? Error)> Register(string email, string password, CancellationToken ct = default) =>
        AccountCall("api/auth/register", new { email, password }, ct);
    public Task<(AccountInfo? Account, string? Error)> Login(string email, string password, CancellationToken ct = default) =>
        AccountCall("api/auth/login", new { email, password }, ct);
    public Task<(AccountInfo? Account, string? Error)> ExternalLogin(string provider, string providerKey, string email, CancellationToken ct = default) =>
        AccountCall("api/auth/external", new { provider, providerKey, email }, ct);

    public async Task<List<ServiceCard>> GetServices(CancellationToken ct = default) => await Get<List<ServiceCard>>("api/catalog/services", ct);

    // Search and filtering happen in the API (in the database query), not in the page.
    public async Task<List<ServiceCard>> SearchServices(string? search, int? categoryId, decimal? maxPrice, int? maxDuration, DateOnly? date, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        if (categoryId.HasValue) query.Add($"categoryId={categoryId}");
        if (maxPrice.HasValue) query.Add("maxPrice=" + maxPrice.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (maxDuration.HasValue) query.Add($"maxDuration={maxDuration}");
        if (date.HasValue) query.Add("date=" + date.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return await Get<List<ServiceCard>>("api/catalog/services" + (query.Count > 0 ? "?" + string.Join('&', query) : ""), ct);
    }
    public async Task<List<PractitionerOption>> GetPractitioners(CancellationToken ct = default) => await Get<List<PractitionerOption>>("api/catalog/practitioners", ct);
    public async Task<List<AppointmentCard>> GetMine(CancellationToken ct = default) => await Get<List<AppointmentCard>>("api/appointments/mine", ct);
    public async Task<List<AppointmentCard>> GetAll(CancellationToken ct = default) => await Get<List<AppointmentCard>>("api/appointments/admin/all", ct);
    public async Task<List<AppointmentCard>> GetRange(DateTime fromUtc, DateTime toUtc, int? practitionerId, CancellationToken ct = default) =>
        await Get<List<AppointmentCard>>($"api/appointments/admin/all?from={fromUtc:yyyy-MM-ddTHH:mm:ssZ}&to={toUtc:yyyy-MM-ddTHH:mm:ssZ}" + (practitionerId.HasValue ? $"&practitionerId={practitionerId}" : ""), ct);
    public async Task<List<CategoryOption>> GetCategories(CancellationToken ct = default) => await Get<List<CategoryOption>>("api/catalog/categories", ct);
    public async Task<List<ServiceCard>> GetAdminServices(CancellationToken ct = default) => await Get<List<ServiceCard>>("api/admin/services", ct);
    public async Task<List<DateTime>> GetAvailability(int service, int practitioner, DateOnly date, CancellationToken ct = default) =>
        await Get<List<DateTime>>($"api/appointments/availability?serviceId={service}&practitionerId={practitioner}&date={date:yyyy-MM-dd}", ct);

    public async Task<(bool Success, string? Error)> Book(int service, int practitioner, DateTime startUtc, CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Post, "api/appointments");
        request.Content = JsonContent.Create(new { serviceId = service, practitionerId = practitioner, startUtc });
        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ReadError(response, ct));
    }

    public async Task<(bool Success, string? Error)> Cancel(int id, CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Post, $"api/appointments/{id}/cancel");
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    public Task<(bool Success, string? Error)> Approve(int id, CancellationToken ct = default) => Post($"api/appointments/{id}/approve", ct);
    public Task<(bool Success, string? Error)> Reject(int id, CancellationToken ct = default) => Post($"api/appointments/{id}/reject", ct);

    private async Task<(bool Success, string? Error)> Post(string path, CancellationToken ct)
    {
        using var request = await Request(HttpMethod.Post, path);
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    public async Task<(bool Success, string? Error)> SaveService(ServiceWrite service, int? id = null, CancellationToken ct = default)
    {
        using var request = await Request(id.HasValue ? HttpMethod.Put : HttpMethod.Post, id.HasValue ? $"api/admin/services/{id}" : "api/admin/services");
        request.Content = JsonContent.Create(service);
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    public async Task<(bool Success, string? Error)> ArchiveService(int id, CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Delete, $"api/admin/services/{id}");
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    public async Task<List<PractitionerAccountCard>> GetAdminPractitioners(CancellationToken ct = default) =>
        await Get<List<PractitionerAccountCard>>("api/admin/practitioners", ct);

    public async Task<(bool Success, string? Error)> LinkPractitioner(int id, string email, CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Put, $"api/admin/practitioners/{id}/account");
        request.Content = JsonContent.Create(new { email });
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    public async Task<(bool Success, string? Error)> UnlinkPractitioner(int id, CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Delete, $"api/admin/practitioners/{id}/account");
        using var response = await http.SendAsync(request, ct);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadError(response, ct));
    }

    // The signed-in doctor's own schedule; Error is set when their account isn't linked to a practitioner.
    public async Task<(DoctorSchedule? Schedule, string? Error)> GetSchedule(CancellationToken ct = default)
    {
        using var request = await Request(HttpMethod.Get, "api/schedule");
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return (null, await ReadError(response, ct));
        return (await response.Content.ReadFromJsonAsync<DoctorSchedule>(ct), null);
    }

    private async Task<T> Get<T>(string path, CancellationToken ct)
    {
        using var request = await Request(HttpMethod.Get, path);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new InvalidOperationException("The clinic API returned an empty response.");
    }

    private static async Task<string> ReadError(HttpResponseMessage response, CancellationToken ct)
    {
        // The API answers { "message": ... }, or a validation problem with an "errors" list.
        const string fallback = "The request could not be completed.";
        var body = await response.Content.ReadAsStringAsync(ct);
        try
        {
            var root = System.Text.Json.JsonDocument.Parse(body).RootElement;
            if (root.TryGetProperty("message", out var message)) return message.GetString() ?? fallback;
            if (root.TryGetProperty("errors", out var errors))
                return string.Join(" ", errors.EnumerateObject().SelectMany(e => e.Value.EnumerateArray()).Select(e => e.GetString()));
            if (root.TryGetProperty("title", out var title)) return title.GetString() ?? fallback;
        }
        catch (System.Text.Json.JsonException) { }
        return fallback;
    }
}
