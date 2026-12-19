using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Auditing;
using TicketGate.Application.Catalog;
using TicketGate.Application.Orders;
using TicketGate.Application.Refunds;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Cancellations;

public sealed record RequestTicketCancellationCommand(Guid TicketId, string? Reason);

/// <summary>
/// The Buyer asks to cancel one of their Valid Tickets, until its Event starts. The Ticket waits as
/// CancellationRequested (no QR, refused at the door) until an Administrator decides; a conditional UPDATE
/// (Valid → CancellationRequested) settles a race with anything else changing it.
/// </summary>
public sealed class RequestTicketCancellationHandler(
    ITicketRepository tickets,
    IEventRepository events,
    ICancellationRepository cancellations,
    TicketViews views,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<RequestTicketCancellationCommand, Result<TicketView>>
{
    public async Task<Result<TicketView>> HandleAsync(
        RequestTicketCancellationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer cancels Tickets.");
        if (await tickets.FindForBuyerAsync(command.TicketId, buyerId, cancellationToken) is not { } ticket)
        {
            return TicketFailures.TicketNotFound;
        }

        if (command.Reason?.Trim() is { Length: > CancellationRequest.MaxReasonLength })
        {
            return CancellationFailures.ReasonTooLong;
        }

        if (ticket.Status != TicketStatus.Valid)
        {
            return TicketFailures.NotValid;
        }

        var @event = await events.FindAsync(ticket.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Ticket {ticket.Id} is gone.");
        var now = clock.GetUtcNow();
        if (now >= @event.Schedule.StartsAt)
        {
            return CancellationFailures.EventStarted;
        }

        var request = ticket.RequestCancellation(@event, command.Reason, now);
        var requested = await unitOfWork.InTransactionAsync(
            async token =>
            {
                if (!await tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Valid, TicketStatus.CancellationRequested, token))
                {
                    return false;
                }

                cancellations.Add(request);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);

        return requested ? await views.ForBuyerAsync(ticket.Id, buyerId, cancellationToken) : TicketFailures.NotValid;
    }
}

public sealed record ListPendingCancellationsQuery;

/// <summary>The Administrator's queue: every pending request, oldest first.</summary>
public sealed class ListPendingCancellationsHandler(ICancellationRepository cancellations)
    : IQueryHandler<ListPendingCancellationsQuery, IReadOnlyList<PendingCancellation>>
{
    public Task<IReadOnlyList<PendingCancellation>> HandleAsync(
        ListPendingCancellationsQuery query, CancellationToken cancellationToken) =>
        cancellations.ListPendingAsync(cancellationToken);
}

public sealed record ApproveCancellationCommand(Guid RequestId);

/// <summary>
/// An Administrator approves a pending request, until its Event starts. In one transaction: the request is decided
/// (the conditional UPDATE that settles two approvals at once), its Ticket cancelled with its unit back on sale, the
/// Devolução of its unit price recorded, and the action audited. After the commit the Devolução is asked of the
/// provider (the refund sweep asks again if it is down).
/// </summary>
public sealed class ApproveCancellationHandler(
    ICancellationRepository cancellations,
    TicketCancellation cancellation,
    DomainEventDispatcher domainEvents,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<ApproveCancellationCommand, Result>
{
    public async Task<Result> HandleAsync(ApproveCancellationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var adminId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator decides.");
        if (await cancellations.FindAsync(command.RequestId, cancellationToken) is not { } request)
        {
            return Result.Fail(CancellationFailures.RequestNotFound);
        }

        if (request.Status != CancellationRequestStatus.Pending)
        {
            return Result.Fail(CancellationFailures.AlreadyDecided);
        }

        var now = clock.GetUtcNow();
        if (await cancellation.EventStartedAsync(request.EventId, now, cancellationToken))
        {
            return Result.Fail(CancellationFailures.EventStartedForAdmin);
        }

        request.Approve(adminId, now);
        var cancelled = await cancellation.CancelAsync(
            request.TicketId,
            TicketStatus.CancellationRequested,
            new AuditEntry(Guid.CreateVersion7(now), now, adminId, AuditActions.CancellationApproved, request.TicketId),
            decide: async token =>
            {
                if (!await cancellations.DecideAsync(request, token))
                {
                    return false;
                }

                // The Buyer's e-mail, saved with the rest of the cancellation.
                await domainEvents.DispatchAsync(request.DomainEvents, token);
                return true;
            },
            cancellationToken);
        return cancelled ? Result.Success() : Result.Fail(CancellationFailures.AlreadyDecided);
    }
}

public sealed record RefuseCancellationCommand(Guid RequestId, string? Reason);

/// <summary>An Administrator refuses a pending request, saying why: its Ticket is Valid again (QR included).</summary>
public sealed class RefuseCancellationHandler(
    ICancellationRepository cancellations,
    CancellationRefusals refusals,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<RefuseCancellationCommand, Result>
{
    public async Task<Result> HandleAsync(RefuseCancellationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var adminId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator decides.");
        if (CancellationFailures.CheckReason(command.Reason) is { } invalid)
        {
            return Result.Fail(invalid);
        }

        if (await cancellations.FindAsync(command.RequestId, cancellationToken) is not { } request)
        {
            return Result.Fail(CancellationFailures.RequestNotFound);
        }

        if (request.Status != CancellationRequestStatus.Pending)
        {
            return Result.Fail(CancellationFailures.AlreadyDecided);
        }

        var now = clock.GetUtcNow();
        request.Refuse(adminId, command.Reason!, now);
        var refused = await refusals.RecordAsync(
            request,
            new AuditEntry(Guid.CreateVersion7(now), now, adminId, AuditActions.CancellationRefused, request.TicketId, request.RefusalReason),
            cancellationToken);
        return refused ? Result.Success() : Result.Fail(CancellationFailures.AlreadyDecided);
    }
}

public sealed record CancelTicketCommand(Guid TicketId, string? Reason);

/// <summary>
/// An Administrator cancels a Valid Ticket directly (e.g. fraud), saying why, with an approved request's
/// consequences: its unit back on sale and its price back to the Buyer. A Ticket with a pending request is decided in
/// the queue instead.
/// </summary>
public sealed class CancelTicketHandler(
    ITicketRepository tickets, TicketCancellation cancellation, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<CancelTicketCommand, Result>
{
    public async Task<Result> HandleAsync(CancelTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var adminId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator cancels.");
        if (CancellationFailures.CheckReason(command.Reason) is { } invalid)
        {
            return Result.Fail(invalid);
        }

        if (await tickets.FindAsync(command.TicketId, cancellationToken) is not { } ticket)
        {
            return Result.Fail(TicketFailures.TicketNotFound);
        }

        if (ticket.Status != TicketStatus.Valid)
        {
            return Result.Fail(TicketFailures.NotValid);
        }

        var reason = command.Reason!.Trim();
        ticket.CancelByAdministrator(reason);
        var now = clock.GetUtcNow();
        var cancelled = await cancellation.CancelAsync(
            ticket.Id,
            TicketStatus.Valid,
            new AuditEntry(Guid.CreateVersion7(now), now, adminId, AuditActions.TicketCancelled, ticket.Id, reason),
            decide: null,
            cancellationToken);
        return cancelled ? Result.Success() : Result.Fail(TicketFailures.NotValid);
    }
}

public sealed record RefuseStartedCancellationRequestsCommand;

/// <summary>
/// The sweep that refuses, by nobody, every request still pending when its Event starts: its Ticket is Valid again,
/// for the door. Safe to run anywhere, several at once included (conditional transitions). Returns how many it refused.
/// </summary>
public sealed class RefuseStartedCancellationRequestsHandler(
    ICancellationRepository cancellations, CancellationRefusals refusals, TimeProvider clock)
    : ICommandHandler<RefuseStartedCancellationRequestsCommand, int>
{
    public const int BatchSize = 100;

    public const string Reason = "O evento começou antes de a solicitação ser analisada.";

    public async Task<int> HandleAsync(RefuseStartedCancellationRequestsCommand command, CancellationToken cancellationToken)
    {
        var refused = 0;
        var now = clock.GetUtcNow();
        foreach (var request in await cancellations.ListPendingOfStartedEventsAsync(now, BatchSize, cancellationToken))
        {
            request.Refuse(null, Reason, now);
            if (await refusals.RecordAsync(request, entry: null, cancellationToken))
            {
                refused++;
            }
        }

        return refused;
    }
}

/// <summary>
/// Records a refusal in one transaction: the request decided (the conditional UPDATE that settles two decisions at
/// once), its Ticket Valid again, the Buyer's e-mail, and the Administrator's action, when an Administrator refused it.
/// </summary>
public sealed partial class CancellationRefusals(
    ICancellationRepository cancellations,
    ITicketRepository tickets,
    IAuditLog audit,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    ILogger<CancellationRefusals> logger)
{
    /// <summary>False when another decision got there first.</summary>
    public Task<bool> RecordAsync(CancellationRequest refused, AuditEntry? entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refused);

        return unitOfWork.InTransactionAsync(
            async token =>
            {
                if (!await cancellations.DecideAsync(refused, token))
                {
                    return false;
                }

                // Never expected (only a decision moves a Ticket out of CancellationRequested). The request is still
                // refused, so it cannot block the queue or the sweep; the Ticket keeps whatever it became.
                if (!await tickets.ChangeStatusAsync(
                        refused.TicketId, TicketStatus.CancellationRequested, TicketStatus.Valid, token))
                {
                    LogTicketMoved(logger, refused.Id, refused.TicketId);
                }

                if (entry is not null)
                {
                    audit.Record(entry);
                }

                await domainEvents.DispatchAsync(refused.DomainEvents, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cancellation request {RequestId} was refused, but its Ticket {TicketId} was no longer CancellationRequested")]
    private static partial void LogTicketMoved(ILogger logger, Guid requestId, Guid ticketId);
}

/// <summary>
/// Cancels a Ticket the way every cancellation does: in one transaction, (optionally) the decision that allows it,
/// the Ticket's conditional transition with its unit back on sale, the Devolução of its unit price out of the Pix
/// that paid its Order, and the audit entry. Then the Devolução is asked of the provider.
/// </summary>
public sealed class TicketCancellation(
    ITicketRepository tickets,
    IOrderRepository orders,
    IEventRepository events,
    IRefundRepository refunds,
    RefundRequests refundRequests,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<bool> EventStartedAsync(Guid eventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var @event = await events.FindAsync(eventId, cancellationToken)
            ?? throw new InvalidOperationException($"Event {eventId} is gone.");
        return now >= @event.Schedule.StartsAt;
    }

    /// <summary>
    /// Cancels the Ticket if it is still <paramref name="from"/> and <paramref name="decide"/> (when given) wins; false
    /// when either lost to another change.
    /// </summary>
    public async Task<bool> CancelAsync(
        Guid ticketId,
        TicketStatus from,
        AuditEntry entry,
        Func<CancellationToken, Task<bool>>? decide,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var ticket = await tickets.FindAsync(ticketId, cancellationToken)
            ?? throw new InvalidOperationException($"Ticket {ticketId} is gone.");
        var order = await orders.FindAsync(ticket.OrderId, cancellationToken)
            ?? throw new InvalidOperationException($"The Order of Ticket {ticketId} is gone.");
        var paidBy = order.PaidByEndToEndId
            ?? throw new InvalidOperationException($"Order {order.Code} has Tickets but no Pix that paid it.");
        // Built once, outside the work: what it holds (the unit price, the Pix that paid) is fixed once the Order is
        // paid, and a replayed work starts from a cleared change tracker and re-checks every condition in the
        // database (the conditional UPDATEs), so adding it again is safe.
        var refund = Refund.OfCancelledTicket(order, ticket, paidBy, clock.GetUtcNow());

        var cancelled = await unitOfWork.InTransactionAsync(
            async token =>
            {
                if (decide is not null && !await decide(token))
                {
                    return false;
                }

                if (!await tickets.CancelAsync(ticketId, from, token))
                {
                    // Lost to another change; a decision that won still needs its Ticket, so this undoes it.
                    return decide is null ? false : throw new InvalidOperationException(
                        $"Ticket {ticketId} changed although its request was decided here.");
                }

                refunds.Add(refund);
                audit.Record(entry);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);

        if (cancelled)
        {
            await refundRequests.SendAsync(refund, cancellationToken);
        }

        return cancelled;
    }
}

/// <summary>The expected refusals of the cancellation use cases.</summary>
internal static class CancellationFailures
{
    public static readonly Failure RequestNotFound =
        new(FailureKind.NotFound, "CancellationRequestNotFound", "Solicitação de cancelamento não encontrada.");

    public static readonly Failure AlreadyDecided =
        new(FailureKind.Conflict, "CancellationAlreadyDecided", "Esta solicitação já foi decidida.");

    public static readonly Failure EventStarted =
        new(FailureKind.Conflict, "EventStarted", "O evento já começou: o ingresso não pode mais ser cancelado.");

    public static readonly Failure EventStartedForAdmin = new(
        FailureKind.Conflict,
        "EventStarted",
        "O evento já começou: a solicitação será recusada automaticamente.");

    public static readonly Failure ReasonTooLong = new(
        FailureKind.Validation,
        "InvalidCancellationReason",
        $"O motivo pode ter no máximo {CancellationRequest.MaxReasonLength} caracteres.",
        "Reason");

    /// <summary>A reason an Administrator must give: present, and not too long.</summary>
    public static Failure? CheckReason(string? reason) => string.IsNullOrWhiteSpace(reason)
        ? new Failure(FailureKind.Validation, "InvalidCancellationReason", "Informe o motivo.", "Reason")
        : reason.Trim().Length > CancellationRequest.MaxReasonLength ? ReasonTooLong : null;
}
