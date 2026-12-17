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

    public async Task<HttpResponseMessage> PostAsync(string url, object? body = null)
    {
        _antiforgeryToken ??= await FetchAntiforgeryTokenAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative))
        {
            Content = body is null ? null : JsonContent.Create(body),
        };
        request.Headers.Add(AntiforgeryHeader, _antiforgeryToken);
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
