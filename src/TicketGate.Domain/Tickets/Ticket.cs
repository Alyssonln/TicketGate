using System.Security.Cryptography;
using System.Text;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Domain.Tickets;

/// <summary>
/// Valid → CheckedIn; Valid → CancellationRequested → Cancelled | Valid; Valid → Cancelled. CheckedIn and Cancelled
/// are final.
/// </summary>
public enum TicketStatus
{
    Valid,
    CheckedIn,
    CancellationRequested,
    Cancelled,
}

/// <summary>
/// Aggregate root: one person's entry to an Event, one per unit of a paid Order. Its QR carries an opaque token
/// that is kept only as a SHA-256 hash, so a leaked database yields no valid QR.
/// </summary>
public sealed class Ticket
{
    /// <summary>128 bits in base64url, without padding.</summary>
    public const int MinimumTokenLength = 22;

    public const int MaxHolderNameLength = 100;

    private Ticket()
    {
        TicketTypeName = null!;
        TokenHash = null!;
    }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid BuyerId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid TicketTypeId { get; private set; }

    /// <summary>The Ticket Type's name as the Order froze it.</summary>
    public string TicketTypeName { get; private set; }

    public TicketStatus Status { get; private set; }

    /// <summary>Which QR is current: regenerating it moves to the next, and the previous stops working.</summary>
    public int QrVersion { get; private set; }

    /// <summary>SHA-256 of the QR's token: what a scan is looked up by.</summary>
#pragma warning disable CA1819 // A column of bytes, compared as a whole.
    public byte[] TokenHash { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset IssuedAt { get; private set; }

    /// <summary>The Holder's name, if the Buyer said who will use this Ticket.</summary>
    public string? HolderName { get; private set; }

    /// <summary>The Holder's CPF, if given; shown only masked.</summary>
    public Cpf? HolderCpf { get; private set; }

    /// <summary>When it was used at the entrance, once it is <see cref="TicketStatus.CheckedIn"/>.</summary>
    public DateTimeOffset? CheckedInAt { get; private set; }

    /// <summary>The Administrator who let it in at the door.</summary>
    public Guid? CheckedInBy { get; private set; }

    /// <summary>Issues the Ticket of one unit of <paramref name="item"/>, whose QR carries <paramref name="token"/>.</summary>
    public static Ticket Issue(Guid id, Order order, OrderItem item, string token, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(item);

        if (order.Status != OrderStatus.Paid)
        {
            throw new DomainException($"Tickets are issued only for a paid Order; {order.Code} is {order.Status}.");
        }

        if (!order.Items.Contains(item))
        {
            throw new DomainException($"The item is not of Order {order.Code}.");
        }

        EnsureLongEnough(token);

        return new Ticket
        {
            Id = id,
            OrderId = order.Id,
            BuyerId = order.BuyerId,
            EventId = order.EventId,
            TicketTypeId = item.TicketTypeId,
            TicketTypeName = item.TicketTypeName,
            Status = TicketStatus.Valid,
            QrVersion = 1,
            TokenHash = HashToken(token),
            IssuedAt = now,
        };
    }

    /// <summary>
    /// Says who will use this Ticket (both optional; blank clears them), until <paramref name="event"/>, its Event,
    /// starts. Only a Valid Ticket gets a Holder.
    /// </summary>
    public void SetHolder(string? name, Cpf? cpf, Event @event, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (@event.Id != EventId)
        {
            throw new DomainException("This is not the Ticket's Event.");
        }

        EnsureValid();
        if (now >= @event.Schedule.StartsAt)
        {
            throw new DomainException("The Event has started: the Holder can no longer change.");
        }

        var trimmed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (trimmed is { Length: > MaxHolderNameLength })
        {
            throw new DomainException($"A Holder's name has at most {MaxHolderNameLength} characters.");
        }

        HolderName = trimmed;
        HolderCpf = cpf;
    }

    /// <summary>
    /// Gives a Valid Ticket a new QR, for when the current one may have leaked: it moves to the next
    /// <see cref="QrVersion"/>, whose token is <paramref name="token"/>, and the previous token stops working at once.
    /// </summary>
    public void RegenerateQr(string token)
    {
        EnsureValid();
        EnsureLongEnough(token);
        QrVersion++;
        TokenHash = HashToken(token);
    }

    /// <summary>
    /// The Buyer asks to cancel this Valid Ticket, until <paramref name="event"/>, its Event, starts: it becomes
    /// CancellationRequested (no longer usable at the door) until an Administrator decides. The reason is optional.
    /// </summary>
    public CancellationRequest RequestCancellation(Event @event, string? reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (@event.Id != EventId)
        {
            throw new DomainException("This is not the Ticket's Event.");
        }

        EnsureValid();
        if (now >= @event.Schedule.StartsAt)
        {
            throw new DomainException("The Event has started: its Tickets can no longer be cancelled on request.");
        }

        var request = CancellationRequest.For(this, reason, now);
        Status = TicketStatus.CancellationRequested;
        return request;
    }

    /// <summary>An Administrator cancels this Valid Ticket directly (e.g. fraud), saying why.</summary>
    public void CancelByAdministrator(string reason)
    {
        EnsureValid();
        if (CancellationRequest.Trimmed(reason, "A cancellation reason") is null)
        {
            throw new DomainException("An Administrator cancelling a Ticket says why.");
        }

        Status = TicketStatus.Cancelled;
    }

    /// <summary>
    /// Why this Ticket cannot enter <paramref name="event"/> at <paramref name="now"/>, or null when it can: its own
    /// state first (another Event's, used, cancelled, cancellation pending), then the Check-in window, which opens
    /// <paramref name="opensBefore"/> the start and closes when the Event ends.
    /// </summary>
    public CheckInRefusal? WhyNotCheckIn(Event @event, DateTimeOffset now, TimeSpan opensBefore)
    {
        ArgumentNullException.ThrowIfNull(@event);

        if (@event.Id != EventId)
        {
            return CheckInRefusal.OtherEvent;
        }

        return Status switch
        {
            TicketStatus.CheckedIn => CheckInRefusal.AlreadyUsed,
            TicketStatus.Cancelled => CheckInRefusal.Cancelled,
            TicketStatus.CancellationRequested => CheckInRefusal.CancellationPending,
            _ when now < @event.CheckInOpensAt(opensBefore) => CheckInRefusal.NotOpenYet,
            _ when now >= @event.Schedule.EndsAt => CheckInRefusal.EventEnded,
            _ => null,
        };
    }

    /// <summary>
    /// Lets this Ticket in, once: CheckedIn at <paramref name="now"/> by <paramref name="administratorId"/>. The
    /// database applies the same rule as a conditional UPDATE, which is what settles two scans at once.
    /// </summary>
    public void CheckIn(Event @event, DateTimeOffset now, TimeSpan opensBefore, Guid administratorId)
    {
        if (WhyNotCheckIn(@event, now, opensBefore) is { } refusal)
        {
            throw new DomainException($"The Ticket cannot be checked in: {refusal}.");
        }

        Status = TicketStatus.CheckedIn;
        CheckedInAt = now;
        CheckedInBy = administratorId;
    }

    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static void EnsureLongEnough(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length < MinimumTokenLength)
        {
            throw new DomainException("A Ticket's token needs at least 128 bits.");
        }
    }

    private void EnsureValid()
    {
        if (Status != TicketStatus.Valid)
        {
            throw new DomainException($"The Ticket is {Status}; only a Valid Ticket changes or is cancelled.");
        }
    }
}
