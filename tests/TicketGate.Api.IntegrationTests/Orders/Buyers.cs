using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>A signed-in Buyer placing, reading and cancelling Orders the way the SPA does.</summary>
internal sealed class BuyerSession(Browser browser)
{
    public Browser Browser => browser;

    public static async Task<BuyerSession> SignUpAsync(TicketGateApiFactory api, string email = "ana@example.com")
    {
        var browser = new Browser(api.CreateClient());
        (await browser.RegisterAsync("Ana Souza", email, "senha-segura")).StatusCode.ShouldBe(HttpStatusCode.Created);
        return new BuyerSession(browser);
    }

    public Task<HttpResponseMessage> PlaceAsync(Event @event, int quantity, string? idempotencyKey = null) =>
        PlaceAsync(new PlaceOrderBody(@event.Id, [new PlaceOrderItemBody(@event.TicketTypes[0].Id, quantity)]), idempotencyKey);

    public Task<HttpResponseMessage> PlaceAsync(PlaceOrderBody body, string? idempotencyKey = null) =>
        browser.PostAsync(
            "/api/orders",
            body,
            new Dictionary<string, string> { ["Idempotency-Key"] = idempotencyKey ?? Guid.NewGuid().ToString() });

    public async Task<OrderBody> PlacedAsync(Event @event, int quantity)
    {
        var response = await PlaceAsync(@event, quantity);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await ReadAsync(response);
    }

    public Task<HttpResponseMessage> GetAsync(Guid orderId) => browser.GetAsync($"/api/orders/{orderId}");

    public Task<HttpResponseMessage> CancelAsync(Guid orderId) => browser.PostAsync($"/api/orders/{orderId}/cancel");

    public static async Task<OrderBody> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;

    public static async Task<OrderProblemBody> ProblemAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<OrderProblemBody>(TestContext.Current.CancellationToken))!;
}
