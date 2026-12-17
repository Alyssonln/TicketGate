using System.Security.Cryptography;
using System.Text;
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

        if (string.IsNullOrEmpty(token) || token.Length < MinimumTokenLength)
        {
            throw new DomainException("A Ticket's token needs at least 128 bits.");
        }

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

    public static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
