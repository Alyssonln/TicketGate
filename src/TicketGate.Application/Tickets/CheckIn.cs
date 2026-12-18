using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Auditing;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Tickets;

/// <summary>Settings under <c>CheckIn</c>.</summary>
public sealed class CheckInOptions
{
    public const string Section = "CheckIn";

    /// <summary>How long before an Event starts its door opens; it closes when the Event ends.</summary>
    public TimeSpan OpensBefore { get; set; } = TimeSpan.FromHours(3);
}

/// <summary>
/// What a scan answers. Accepted, it shows the Ticket Type and the Holder to check against a document. Refused, it
/// says why (<see cref="Refusal"/>), with what goes with the reason: when it was used, or when the door opens.
/// </summary>
public sealed record CheckInResult(
    bool Accepted,
    CheckInRefusal? Refusal,
    string? TicketTypeName,
    string? HolderName,
    DateTimeOffset? CheckedInAt,
    DateTimeOffset? OpensAt)
{
    public static CheckInResult NotFound { get; } = new(false, CheckInRefusal.NotFound, null, null, null, null);
}

/// <param name="Code">What the QR carries (the Ticket's token), scanned or typed.</param>
public sealed record CheckInTicketCommand(Guid EventId, string? Code);

/// <summary>
/// The door: a Valid Ticket of the Event enters once, from <see cref="CheckInOptions.OpensBefore"/> the start until
/// the end. The conditional UPDATE (Valid, this Event, this QR) settles two scans at once; when it loses, the Ticket
/// is read again to say why. Every entry is audited.
/// </summary>
public sealed class CheckInTicketHandler(
    IEventRepository events,
    ITicketRepository tickets,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IOptions<CheckInOptions> options,
    TimeProvider clock) : ICommandHandler<CheckInTicketCommand, Result<CheckInResult>>
{
    private static readonly Failure CodeMissing =
        new(FailureKind.Validation, "CheckInCodeMissing", "Leia o QR ou digite o código do ingresso.", "Code");

    private static readonly Failure EventNotFound = new(FailureKind.NotFound, "EventNotFound", "Evento não encontrado.");

    public async Task<Result<CheckInResult>> HandleAsync(CheckInTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var adminId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator checks in.");
        if (string.IsNullOrWhiteSpace(command.Code))
        {
            return CodeMissing;
        }

        if (await events.FindAsync(command.EventId, cancellationToken) is not { } @event)
        {
            return EventNotFound;
        }

        var code = command.Code.Trim();
        if (await tickets.FindByTokenAsync(code, cancellationToken) is not { } ticket)
        {
            return CheckInResult.NotFound;
        }

        var opensBefore = options.Value.OpensBefore;
        var now = clock.GetUtcNow();
        if (ticket.WhyNotCheckIn(@event, now, opensBefore) is null)
        {
            // The domain's transition first (its rule); the conditional UPDATE then makes it so, or loses to another scan.
            ticket.CheckIn(@event, now, opensBefore, adminId);
            var entered = await unitOfWork.InTransactionAsync(
                async token =>
                {
                    if (!await tickets.CheckInAsync(ticket.Id, @event.Id, ticket.TokenHash, now, adminId, token))
                    {
                        return false;
                    }

                    audit.Record(new AuditEntry(Guid.CreateVersion7(now), now, adminId, AuditActions.TicketCheckedIn, ticket.Id));
                    await unitOfWork.SaveChangesAsync(token);
                    return true;
                },
                cancellationToken);
            if (entered)
            {
                return new CheckInResult(true, null, ticket.TicketTypeName, ticket.HolderName, now, null);
            }

            // Another scan (or change) got there first: what the Ticket is now says why.
            if (await tickets.FindByTokenAsync(code, cancellationToken) is not { } changed)
            {
                return CheckInResult.NotFound;
            }

            ticket = changed;
        }

        var refusal = ticket.WhyNotCheckIn(@event, now, opensBefore)
            ?? throw new InvalidOperationException($"Ticket {ticket.Id} could neither be checked in nor be refused.");
        // Another Event's Ticket: nothing of it is shown at this door.
        if (refusal == CheckInRefusal.OtherEvent)
        {
            return new CheckInResult(false, refusal, null, null, null, null);
        }

        return new CheckInResult(
            false,
            refusal,
            ticket.TicketTypeName,
            ticket.HolderName,
            refusal == CheckInRefusal.AlreadyUsed ? ticket.CheckedInAt : null,
            refusal == CheckInRefusal.NotOpenYet ? @event.CheckInOpensAt(opensBefore) : null);
    }
}
