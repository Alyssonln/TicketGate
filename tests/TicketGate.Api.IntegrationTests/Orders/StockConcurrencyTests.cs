using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>Never oversell: hundreds of Buyers racing for the last Tickets (ADR 0002).</summary>
public sealed class StockConcurrencyTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private const int Buyers = 500;
    private const int Capacity = 100;

    [Fact]
    public async Task Five_hundred_simultaneous_orders_for_a_hundred_tickets_sell_exactly_a_hundred()
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync(ticketTypes: [("Pista", 180m, Capacity)]);
        var buyers = new List<BuyerSession>();
        foreach (var batch in Enumerable.Range(0, Buyers).Chunk(50))
        {
            buyers.AddRange(await Task.WhenAll(batch.Select(i => BuyerSession.SignUpAsync(Api, $"comprador{i}@example.com"))));
        }

        using var start = new SemaphoreSlim(0);
        var attempts = buyers.Select(async buyer =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await buyer.PlaceAsync(@event, 1);
        }).ToList();
        start.Release(Buyers);
        var responses = await Task.WhenAll(attempts);

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(Capacity);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(Buyers - Capacity);
        foreach (var refused in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            (await BuyerSession.ProblemAsync(refused)).Code.ShouldBe("StockUnavailable");
        }

        var details = await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        details!.TicketTypes.Single().Available.ShouldBe(0);
        Api.PixGateway.Created.Count.ShouldBe(Capacity);
    }
}
