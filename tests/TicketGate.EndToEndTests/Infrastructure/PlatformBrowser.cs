using System.Net;
using System.Net.Http.Json;

namespace TicketGate.EndToEndTests.Infrastructure;

/// <summary>
/// Plays the hosting ingress in front of the API (ADR 0004): the request says it came over HTTPS
/// (<c>X-Forwarded-Proto</c>), so the API issues its Secure cookies, and those are kept and sent back as a browser
/// on the HTTPS origin would.
/// </summary>
internal sealed class IngressHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private static readonly Uri Origin = new("https://ticketgate.test");
    private readonly CookieContainer _cookies = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Add("X-Forwarded-Proto", "https");
        var cookies = _cookies.GetCookieHeader(Origin);
        if (cookies.Length > 0)
        {
            request.Headers.Add("Cookie", cookies);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var setCookie in setCookies)
            {
                _cookies.SetCookies(Origin, setCookie);
            }
        }

        return response;
    }
}

/// <summary>Talks to the platform's API like the SPA does: cookies, and the antiforgery token on every mutation.</summary>
public sealed class PlatformBrowser(HttpClient client) : IDisposable
{
    private string? _antiforgeryToken;

    public async Task SignUpAsync(string name, string email, string password) =>
        (await PostAsync("/api/account/register", new { name, email, password })).StatusCode.ShouldBe(HttpStatusCode.Created);

    public async Task LogInAsync(string email, string password) =>
        (await PostAsync("/api/account/login", new { email, password })).StatusCode.ShouldBe(HttpStatusCode.OK);

    public async Task<T> GetAsync<T>(string url)
    {
        var response = await client.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    public async Task<HttpResponseMessage> PostAsync(string url, object body, IReadOnlyDictionary<string, string>? headers = null)
    {
        _antiforgeryToken ??= (await GetAsync<AntiforgeryTokenBody>("/api/antiforgery/token")).Token;

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("X-XSRF-TOKEN", _antiforgeryToken);
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.Add(name, value);
        }

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        // The token is bound to the user: signing in makes it stale.
        if (url.StartsWith("/api/account/", StringComparison.Ordinal))
        {
            _antiforgeryToken = null;
        }

        return response;
    }

    public void Dispose() => client.Dispose();

    private sealed record AntiforgeryTokenBody(string Token);
}
