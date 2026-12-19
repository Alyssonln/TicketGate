using Microsoft.Extensions.Options;
using TicketGate.Application.Accounts;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Emails;

/// <summary>
/// Queues an e-mail to a Buyer in the outbox: renders it now (the outbox keeps what was said, as it was said) and
/// tracks it for the caller's unit of work, which saves it with the fact it tells of.
/// </summary>
public sealed class BuyerEmails(
    IAccountService accounts,
    IEmailRenderer renderer,
    IEmailOutbox outbox,
    IOptions<EmailOptions> options,
    TimeProvider clock)
{
    public EmailOptions Options => options.Value;

    /// <param name="compose">What to say, given the Buyer's name.</param>
    public async Task QueueAsync(
        EmailKind kind, Guid subjectId, Guid buyerId, Func<string, EmailContent> compose, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(compose);

        var buyer = await accounts.FindAsync(buyerId, cancellationToken)
            ?? throw new InvalidOperationException($"Buyer {buyerId} has no account to write to.");
        var content = compose(buyer.Name);
        var html = await renderer.RenderHtmlAsync(content, cancellationToken);
        outbox.Enqueue(OutgoingEmail.Queue(kind, subjectId, buyerId, buyer.Email, content.Subject, html, clock.GetUtcNow()));
    }

    public static EmailEvent Describe(Event @event)
    {
        ArgumentNullException.ThrowIfNull(@event);

        return new EmailEvent(
            @event.Name,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            @event.Schedule.StartsAt,
            @event.Schedule.TimeZoneId);
    }

    public static IReadOnlyList<EmailOrderItem> Items(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        return [.. order.Items.Select(i => new EmailOrderItem(i.TicketTypeName, i.Quantity, i.UnitPrice.Amount))];
    }
}
