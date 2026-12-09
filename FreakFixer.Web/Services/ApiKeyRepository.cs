using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace FreakFixer.Web.Services;

// Where the website keeps the keys that sign its login cookies and form tokens: in the API
// (api/internal/data-protection-keys), not in a database of its own. Keys survive restarts and
// redeploys, so nobody is signed out. ASP.NET Core calls these methods rarely (it caches the keys).
public sealed class ApiKeyRepository(IHttpClientFactory clients, JwtTokenFactory tokens, ILogger<ApiKeyRepository> logger) : IXmlRepository
{
    public const string ClientName = "clinic-api-keys";
    private const string Path = "api/internal/data-protection-keys";
    private sealed record KeyDto(string? FriendlyName, string Xml);

    public IReadOnlyCollection<XElement> GetAllElements() =>
        WithRetry(client =>
        {
            using var response = client.Send(Authorized(new HttpRequestMessage(HttpMethod.Get, Path)));
            response.EnsureSuccessStatusCode();
            var keys = JsonSerializer.Deserialize<List<KeyDto>>(response.Content.ReadAsStream(), JsonSerializerOptions.Web) ?? [];
            return (IReadOnlyCollection<XElement>)keys.Select(k => XElement.Parse(k.Xml)).ToList();
        });

    public void StoreElement(XElement element, string friendlyName) =>
        WithRetry(client =>
        {
            using var request = Authorized(new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(new KeyDto(friendlyName, element.ToString(SaveOptions.DisableFormatting))) });
            using var response = client.Send(request);
            response.EnsureSuccessStatusCode();
            return true;
        });

    private HttpRequestMessage Authorized(HttpRequestMessage request)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateService());
        return request;
    }

    // The API may be starting (or waking from scale-to-zero on Azure), so try a few times.
    private T WithRetry<T>(Func<HttpClient, T> call)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return call(clients.CreateClient(ClientName)); }
            catch (Exception ex) when (attempt < 4 && ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning(ex, "Could not reach the API for sign-in keys (attempt {Attempt}); retrying", attempt);
                Thread.Sleep(TimeSpan.FromSeconds(3 * attempt));
            }
        }
    }
}
