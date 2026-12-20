using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Application.Payments;
using TicketGate.SweepJob;

namespace TicketGate.Api.IntegrationTests.Hosting;

/// <summary>
/// The scheduled Job of production: a process of its own, with no API running beside it, that settles what is overdue
/// in the same database and ends (ADR 0004).
/// </summary>
public sealed class SweepJobTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    [Fact]
    public async Task A_run_expires_the_overdue_order_and_puts_its_tickets_back_on_sale()
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        (await RunAsync(ConnectionString)).ShouldBeTrue();

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
        var details = await Api.CreateClient().GetStringAsync(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        details.ShouldContain("\"available\":100");
    }

    [Fact]
    public async Task A_run_that_cannot_reach_the_database_is_a_failed_one()
    {
        (await RunAsync(UnreachableDatabase.ConnectionString)).ShouldBeFalse();
    }

    private async Task<bool> RunAsync(string connectionString)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:ticketgate"] = connectionString,
            ["Tickets:TokenKey"] = "chave-dos-tokens-de-ingresso-de-teste",
            ["Aspire:Npgsql:EntityFrameworkCore:PostgreSQL:DisableRetry"] = "true",
        });
        builder.AddSweepJob();
        // The test's clock and the same Pix provider as the API's.
        builder.Services.AddSingleton<TimeProvider>(Api.Clock);
        builder.Services.AddSingleton<IPixGateway>(Api.PixGateway);

        using var host = builder.Build();
        return await host.Services.GetRequiredService<SweepRun>().RunAsync(TestContext.Current.CancellationToken);
    }
}
