using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TicketGate.Application.Accounts;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Emails;

/// <summary>
/// Queues an e-mail to a Buyer in the outbox: renders it now (the outbox keeps what was said, as it was said) and
/// tracks it for the caller's unit of work, which saves it with the fact it tells of.
/// </summary>
/// <remarks>
/// It runs inside the business transaction, so it must never be what undoes the fact: if the e-mail cannot be put
/// together (the Buyer's account or a record it needs is gone, a template fails), that is logged and no e-mail is
/// queued, and the fact stands. A failing database is another matter: the transaction cannot go on anyway.
/// </remarks>
public sealed partial class BuyerEmails(
    IAccountService accounts,
    IEmailRenderer renderer,
    IEmailOutbox outbox,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<BuyerEmails> logger)
{
    public EmailOptions Options => options.Value;

    /// <param name="compose">What to say, given the Buyer's name: it may read what it needs to say it.</param>
    public async Task QueueAsync(
        EmailKind kind,
        Guid subjectId,
        Guid buyerId,
        Func<string, CancellationToken, Task<EmailContent>> compose,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(compose);

        try
        {
            var buyer = await accounts.FindAsync(buyerId, cancellationToken)
                ?? throw new InvalidOperationException($"Buyer {buyerId} has no account to write to.");
            var content = await compose(buyer.Name, cancellationToken);
            var html = await renderer.RenderHtmlAsync(content, cancellationToken);
            outbox.Enqueue(OutgoingEmail.Queue(kind, subjectId, buyerId, buyer.Email, content.Subject, html, clock.GetUtcNow()));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNotQueued(logger, exception, kind, subjectId);
        }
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

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Kind} e-mail about {SubjectId} could not be put together; none was queued, and the fact stands")]
    private static partial void LogNotQueued(ILogger logger, Exception exception, EmailKind kind, Guid subjectId);
}
