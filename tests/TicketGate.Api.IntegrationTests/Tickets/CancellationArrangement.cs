using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Tickets;

/// <summary>A pending Solicitação de Cancelamento in the Administrator's queue.</summary>
public sealed record PendingCancellationBody(
    Guid Id,
    Guid TicketId,
    Guid OrderId,
    string OrderCode,
    Guid EventId,
    string EventName,
    DateTimeOffset EventStartsAt,
    string TimeZone,
    string TicketTypeName,
    decimal UnitPrice,
    string BuyerName,
    string BuyerEmail,
    string? HolderName,
    string? Reason,
    DateTimeOffset RequestedAt);

/// <summary>A Buyer with a paid Ticket, asking to cancel it, and the Administrator deciding, as the SPA does.</summary>
internal sealed class CancellationArrangement(TicketGateApiFactory api)
{
    public CatalogArrangement Catalog => new(api);

    /// <summary>A Buyer who paid one Pista (R$ 180) of a 100-unit Event, with the Pix that paid it.</summary>
    public async Task<(BuyerSession Buyer, Event Event, OrderBody Order, PixBody Pix, TicketBody Ticket)> PaidTicketAsync(
        DateTimeOffset? eventStartsAt = null, int quantity = 1)
    {
        var @event = await Catalog.AddEventAsync(startsAt: eventStartsAt, ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(api);
        var order = await buyer.PlacedAsync(@event, quantity);
        var pix = await new PixWebhooks(api).PayAsync(order);
        return (buyer, @event, order, pix, (await buyer.TicketsAsync())[0]);
    }

    public static Task<HttpResponseMessage> RequestAsync(BuyerSession buyer, Guid ticketId, string? reason = null) =>
        buyer.Browser.PostAsync($"/api/tickets/{ticketId}/cancellation", new { reason });

    public static async Task<IReadOnlyList<PendingCancellationBody>> QueueAsync(Browser admin)
    {
        var response = await admin.GetAsync("/api/admin/cancellation-requests");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<PendingCancellationBody>>(
            TestContext.Current.CancellationToken))!;
    }

    public static Task<HttpResponseMessage> ApproveAsync(Browser admin, Guid requestId) =>
        admin.PostAsync($"/api/admin/cancellation-requests/{requestId}/approve");

    public static Task<HttpResponseMessage> RefuseAsync(Browser admin, Guid requestId, string? reason) =>
        admin.PostAsync($"/api/admin/cancellation-requests/{requestId}/refuse", new { reason });

    public static Task<HttpResponseMessage> CancelDirectlyAsync(Browser admin, Guid ticketId, string? reason) =>
        admin.PostAsync($"/api/admin/tickets/{ticketId}/cancel", new { reason });

    /// <summary>Runs the sweep that refuses the requests of Events that have started.</summary>
    public async Task<int> StartedEventsSweepAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<RefuseStartedCancellationRequestsCommand, int>>()
            .HandleAsync(new RefuseStartedCancellationRequestsCommand(), TestContext.Current.CancellationToken);
    }

    public async Task<int> AvailableAsync(Event @event)
    {
        var details = await api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        return details!.TicketTypes.Single().Available;
    }

    public static async Task<TicketBody> TicketAsync(BuyerSession buyer, Guid ticketId) =>
        (await buyer.TicketsAsync()).Single(t => t.Id == ticketId);
}
