using System.Net;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Infrastructure.Persistence;
using TicketGate.Infrastructure.Persistence.Seed;

namespace TicketGate.Api.IntegrationTests.Hosting;

/// <summary>
/// With scale to zero every start of the API is a new machine (ADR 0004): the keys of the session cookie live in the
/// database, so a Buyer stays signed in across them, and across the demo's reset of everything else.
/// </summary>
public sealed class SessionKeysTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly Dictionary<string, string?> KeysInDatabase = new() { ["Sessions:KeysInDatabase"] = "true" };

    [Fact]
    public async Task A_buyer_stays_signed_in_after_the_api_restarts()
    {
        var cookies = new CookieContainer();
        await using (var before = new TicketGateApiFactory(ConnectionString, KeysInDatabase))
        {
            var buyer = new Browser(before.CreateDefaultClient(before.ClientOptions.BaseAddress, new CookieContainerHandler(cookies)));
            (await buyer.RegisterAsync("Ana", "ana@example.com", "senha-da-ana")).EnsureSuccessStatusCode();
        }

        await using var after = new TicketGateApiFactory(ConnectionString, KeysInDatabase);
        var returning = new Browser(after.CreateDefaultClient(after.ClientOptions.BaseAddress, new CookieContainerHandler(cookies)));

        (await returning.GetAsync("/api/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        // This machine's own key store would have kept the session too: the key must be the database's.
        (await CountKeysAsync(after)).ShouldBe(1);
    }

    [Fact]
    public async Task The_demo_reset_keeps_the_keys()
    {
        await using var api = new TicketGateApiFactory(ConnectionString, KeysInDatabase);
        (await new Browser(api.CreateClient()).RegisterAsync("Ana", "ana@example.com", "senha-da-ana")).EnsureSuccessStatusCode();

        await using (var scope = api.Services.CreateAsyncScope())
        {
            await DemoReset.WipeAsync(
                scope.ServiceProvider.GetRequiredService<TicketGateDbContext>(), TestContext.Current.CancellationToken);
        }

        (await CountKeysAsync(api)).ShouldBe(1);
    }

    private static async Task<int> CountKeysAsync(TicketGateApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TicketGateDbContext>()
            .DataProtectionKeys.CountAsync(TestContext.Current.CancellationToken);
    }
}
