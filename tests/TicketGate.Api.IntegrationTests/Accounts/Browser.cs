using System.Net.Http.Json;

namespace TicketGate.Api.IntegrationTests.Accounts;

/// <summary>
/// Talks to the API like the SPA does: keeps the cookies, fetches an antiforgery token and sends it
/// in a header on every mutation, and asks for a new one whenever the signed-in user changes.
/// </summary>
internal sealed class Browser(HttpClient client)
{
    public const string AntiforgeryHeader = "X-XSRF-TOKEN";

    private string? _antiforgeryToken;

    public HttpClient Client => client;

    public Task<HttpResponseMessage> GetAsync(string url) =>
        client.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null, IReadOnlyDictionary<string, string>? headers = null) =>
        SendAsync(HttpMethod.Post, url, body is null ? null : JsonContent.Create(body), headers);

    public Task<HttpResponseMessage> PutAsync(string url, object body) =>
        SendAsync(HttpMethod.Put, url, JsonContent.Create(body));

    /// <summary>Sends one file as <c>multipart/form-data</c>, the way a file input does.</summary>
    public Task<HttpResponseMessage> PutFileAsync(string url, string field, string fileName, string contentType, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent { { file, field, fileName } };
        return SendAsync(HttpMethod.Put, url, form);
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, HttpContent? content, IReadOnlyDictionary<string, string>? headers = null)
    {
        _antiforgeryToken ??= await FetchAntiforgeryTokenAsync();

        using var request = new HttpRequestMessage(method, new Uri(url, UriKind.Relative)) { Content = content };
        request.Headers.Add(AntiforgeryHeader, _antiforgeryToken);
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.Add(name, value);
        }
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // The token is bound to the user: signing in or out makes it stale, as the SPA knows.
        if (url.StartsWith("/api/account/", StringComparison.Ordinal))
        {
            _antiforgeryToken = null;
        }

        return response;
    }

    public Task<HttpResponseMessage> RegisterAsync(string name, string email, string password) =>
        PostAsync("/api/account/register", new { name, email, password });

    public Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        PostAsync("/api/account/login", new { email, password });

    public Task<HttpResponseMessage> LogoutAsync() => PostAsync("/api/account/logout");

    private async Task<string> FetchAntiforgeryTokenAsync()
    {
        var body = await client.GetFromJsonAsync<AntiforgeryTokenBody>(
            new Uri("/api/antiforgery/token", UriKind.Relative), TestContext.Current.CancellationToken);
        return body!.Token;
    }
}

public sealed record AntiforgeryTokenBody(string Token);

/// <summary>The JSON contract of <c>GET /api/me</c> (also returned by register and login).</summary>
public sealed record MeBody(Guid Id, string Name, string Email, IReadOnlyList<string> Roles);
