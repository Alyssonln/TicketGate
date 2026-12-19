using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Infrastructure.Persistence.Seed;

namespace TicketGate.Api.IntegrationTests.Demo;

/// <summary>The demo as a recruiter meets it: its seed, a fresh browser, and the in-app inbox.</summary>
internal sealed class DemoArrangement(TicketGateApiFactory api)
{
    /// <summary>Applies the demo's seed as the migration service does.</summary>
    public async Task SeedAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        await DemoSeeder.SeedAsync(scope.ServiceProvider, api.Clock, TestContext.Current.CancellationToken);
    }

    /// <summary>DemoMode on, the demo's Administrator seeded (as the migration service does), then the demo's seed.</summary>
    public async Task SeedWithAdminAsync()
    {
        api.DemoMode = true;
        await new AdminArrangement(api).SignInAsAdminAsync();
        await SeedAsync();
    }

    /// <summary>A browser nobody signed in on yet, keeping its cookies.</summary>
    public Browser NewBrowser() =>
        new(api.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler(new CookieContainer())));

    public static async Task<IReadOnlyList<DemoEmailBody>> InboxAsync(Browser browser) =>
        await ReadAsync<IReadOnlyList<DemoEmailBody>>(await browser.GetAsync("/api/demo/emails"));

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, response.RequestMessage?.RequestUri?.ToString());
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }
}

/// <summary>An e-mail in the demo's in-app inbox.</summary>
public sealed record DemoEmailBody(Guid Id, string Kind, string To, string Subject, string Html, DateTimeOffset QueuedAt, DateTimeOffset? SentAt);

/// <summary>What the SPA needs to know of the demo.</summary>
public sealed record DemoSettingsBody(bool Enabled, Uri? FakeBankUrl);
