using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Application.Tickets;

namespace TicketGate.Api.IntegrationTests.Tickets;

/// <summary>
/// In "Meus ingressos" the Buyer says who will use each Ticket (its Holder) until the Event starts, and can swap a
/// QR that may have leaked for a new one; the old one stops working at once.
/// </summary>
public sealed class TicketHolderAndQrTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task The_buyer_names_the_holder_and_sees_the_cpf_masked()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync();

        var response = await buyer.SetHolderAsync(ticket.Id, "  Bruno Lima ", "529.982.247-25");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await BuyerSession.ReadTicketAsync(response);
        updated.HolderName.ShouldBe("Bruno Lima");
        updated.HolderCpf.ShouldBe("***.982.247-**");
        var listed = (await buyer.TicketsAsync()).Single();
        listed.HolderName.ShouldBe("Bruno Lima");
        listed.HolderCpf.ShouldBe("***.982.247-**");
    }

    [Fact]
    public async Task The_holder_can_be_changed_and_both_fields_are_optional()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync();
        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", "52998224725");

        var response = await buyer.SetHolderAsync(ticket.Id, "Carla Dias", "");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listed = (await buyer.TicketsAsync()).Single();
        listed.HolderName.ShouldBe("Carla Dias");
        listed.HolderCpf.ShouldBeNull();
    }

    [Fact]
    public async Task Without_a_cpf_the_current_one_is_kept_and_an_empty_one_removes_it()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync();
        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", "52998224725");

        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima Souza", null);
        var kept = (await buyer.TicketsAsync()).Single();
        kept.HolderName.ShouldBe("Bruno Lima Souza");
        kept.HolderCpf.ShouldBe("***.982.247-**");

        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima Souza", "");
        (await buyer.TicketsAsync()).Single().HolderCpf.ShouldBeNull();
    }

    [Fact]
    public async Task A_cpf_with_wrong_check_digits_is_refused_and_nothing_changes()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync();

        var response = await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", "529.982.247-24");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Errors.ShouldContainKey("Cpf");
        (await buyer.TicketsAsync()).Single().HolderName.ShouldBeNull();
    }

    [Fact]
    public async Task The_holder_cannot_change_once_the_event_has_started()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync(startsIn: TimeSpan.FromDays(1));
        Api.Clock.Advance(TimeSpan.FromDays(1));

        var response = await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ProblemAsync(response)).Code.ShouldBe("EventStarted");
        (await buyer.TicketsAsync()).Single().HolderName.ShouldBeNull();
    }

    [Fact]
    public async Task Another_buyers_ticket_is_not_found()
    {
        var (_, ticket) = await BuyerWithATicketAsync();
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");

        (await bruno.SetHolderAsync(ticket.Id, "Bruno Lima", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await bruno.RegenerateQrAsync(ticket.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_new_qr_replaces_the_old_one_which_stops_working_at_once()
    {
        var (buyer, ticket) = await BuyerWithATicketAsync();
        var oldToken = ticket.QrCode!;

        var response = await buyer.RegenerateQrAsync(ticket.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var newToken = (await BuyerSession.ReadTicketAsync(response)).QrCode!;
        newToken.ShouldNotBe(oldToken);
        newToken.Length.ShouldBeGreaterThanOrEqualTo(22);
        (await buyer.TicketsAsync()).Single().QrCode.ShouldBe(newToken);
        (await FindByTokenAsync(oldToken)).ShouldBeNull();
        (await FindByTokenAsync(newToken))!.Id.ShouldBe(ticket.Id);
    }

    private async Task<(BuyerSession Buyer, TicketBody Ticket)> BuyerWithATicketAsync(TimeSpan? startsIn = null)
    {
        var @event = await Catalog.AddEventAsync(
            startsAt: CatalogArrangement.Now + (startsIn ?? TimeSpan.FromDays(30)),
            ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        await Pix.PayAsync(await buyer.PlacedAsync(@event, 1));
        return (buyer, (await buyer.TicketsAsync()).Single());
    }

    /// <summary>What a scan at the entrance looks a QR up by (Check-in).</summary>
    private async Task<Domain.Tickets.Ticket?> FindByTokenAsync(string token)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITicketRepository>()
            .FindByTokenAsync(token, TestContext.Current.CancellationToken);
    }
}
