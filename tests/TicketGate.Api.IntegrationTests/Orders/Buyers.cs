using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>A signed-in Buyer placing, reading and cancelling Orders the way the SPA does.</summary>
internal sealed class BuyerSession(Browser browser, CookieContainer? cookies = null)
{
    public Browser Browser => browser;

    /// <summary>The session's cookies, for clients other than <see cref="Browser"/> (the real-time hub).</summary>
    public CookieContainer Cookies => cookies ?? throw new InvalidOperationException("This session keeps no cookies.");

    public static async Task<BuyerSession> SignUpAsync(TicketGateApiFactory api, string email = "ana@example.com")
    {
        var cookies = new CookieContainer();
        var browser = new Browser(api.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler(cookies)));
        (await browser.RegisterAsync("Ana Souza", email, "senha-segura")).StatusCode.ShouldBe(HttpStatusCode.Created);
        return new BuyerSession(browser, cookies);
    }

    public async Task<IReadOnlyList<TicketBody>> TicketsAsync()
    {
        var response = await browser.GetAsync("/api/tickets");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<TicketBody>>(TestContext.Current.CancellationToken))!;
    }

    public Task<HttpResponseMessage> SetHolderAsync(Guid ticketId, string? name, string? cpf) =>
        browser.PutAsync($"/api/tickets/{ticketId}/holder", new { name, cpf });

    public Task<HttpResponseMessage> RegenerateQrAsync(Guid ticketId) => browser.PostAsync($"/api/tickets/{ticketId}/qr");

    public static async Task<TicketBody> ReadTicketAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<TicketBody>(TestContext.Current.CancellationToken))!;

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
