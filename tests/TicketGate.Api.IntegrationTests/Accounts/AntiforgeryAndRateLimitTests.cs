using System.Globalization;
using System.Net;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Accounts;

/// <summary>Protections that answer before any database work, so no database is needed.</summary>
public sealed class AntiforgeryAndRateLimitTests : IAsyncLifetime
{
    private const int AccountPermitLimit = 3;

    private readonly TicketGateApiFactory _api = new(
        UnreachableDatabase.ConnectionString,
        new Dictionary<string, string?> { ["RateLimiting:Account:PermitLimit"] = AccountPermitLimit.ToString(CultureInfo.InvariantCulture) });

    [Fact]
    public async Task A_mutation_without_the_antiforgery_token_is_refused()
    {
        var response = await _api.CreateClient().PostAsync(
            new Uri("/api/account/logout", UriKind.Relative), content: null, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task A_mutation_with_a_forged_antiforgery_token_is_refused()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/account/logout", UriKind.Relative));
        request.Headers.Add(Browser.AntiforgeryHeader, "forjado");

        var response = await _api.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_mutation_with_the_antiforgery_token_goes_through()
    {
        var response = await new Browser(_api.CreateClient()).LogoutAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_antiforgery_cookie_is_http_only_secure_and_same_site_strict()
    {
        var response = await _api.CreateClient().GetAsync(
            new Uri("/api/antiforgery/token", UriKind.Relative), TestContext.Current.CancellationToken);

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("TicketGate.Antiforgery=", StringComparison.Ordinal));
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
    }

    [Theory]
    [InlineData("/api/account/login")]
    [InlineData("/api/account/register")]
    public async Task Sign_in_and_registration_attempts_are_rate_limited(string url)
    {
        var client = _api.CreateClient();
        var statuses = new List<HttpStatusCode>();

        for (var attempt = 0; attempt <= AccountPermitLimit; attempt++)
        {
            // No antiforgery token: refused (400) without touching the database, but still an attempt.
            var response = await client.PostAsync(
                new Uri(url, UriKind.Relative), content: null, TestContext.Current.CancellationToken);
            statuses.Add(response.StatusCode);
        }

        statuses.Take(AccountPermitLimit).ShouldAllBe(status => status == HttpStatusCode.BadRequest);
        statuses.Last().ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Each_client_address_behind_the_ingress_has_its_own_limit()
    {
        var client = _api.CreateClient();

        for (var attempt = 0; attempt < AccountPermitLimit; attempt++)
        {
            await AttemptFromAsync(client, "203.0.113.10");
        }

        (await AttemptFromAsync(client, "203.0.113.10")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await AttemptFromAsync(client, "198.51.100.20")).ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<HttpStatusCode> AttemptFromAsync(HttpClient client, string clientAddress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/account/login", UriKind.Relative));
        // What the ingress appends; anything a client puts before it is not trusted.
        request.Headers.Add("X-Forwarded-For", $"10.0.0.1, {clientAddress}");
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _api.DisposeAsync();
}
