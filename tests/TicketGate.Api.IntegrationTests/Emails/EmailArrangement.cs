using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Emails;

namespace TicketGate.Api.IntegrationTests.Emails;

/// <summary>Reads a Buyer's outbox and runs the delivery, as the e-mail tests need.</summary>
internal sealed class EmailArrangement(TicketGateApiFactory api)
{
    /// <summary>What the outbox holds for this Buyer, oldest first.</summary>
    public async Task<IReadOnlyList<OutgoingEmail>> OutboxAsync(BuyerSession buyer)
    {
        var me = await buyer.Browser.GetAsync("/api/me");
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = (await me.Content.ReadFromJsonAsync<MeBody>(TestContext.Current.CancellationToken))!.Id;

        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailOutbox>()
            .ListForRecipientAsync(id, TestContext.Current.CancellationToken);
    }

    /// <summary>One run of the delivery, as the background service does it.</summary>
    public async Task<EmailDeliveryResult> DeliverAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<SendPendingEmailsCommand, EmailDeliveryResult>>()
            .HandleAsync(new SendPendingEmailsCommand(), TestContext.Current.CancellationToken);
    }

    private sealed record MeBody(Guid Id);
}
