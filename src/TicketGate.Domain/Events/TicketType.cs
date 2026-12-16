namespace TicketGate.Domain.Events;

/// <summary>A category of access to an Event (e.g. Pista, VIP, Meia) with its own price and stock.</summary>
public sealed class TicketType
{
    private TicketType()
    {
        Name = null!;
        Price = null!;
    }

    internal TicketType(Guid id, string name, Money price, int capacity)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("A Ticket Type needs a name.");
        }

        if (capacity <= 0)
        {
            throw new DomainException("A Ticket Type needs a positive capacity.");
        }

        Id = id;
        Name = name.Trim();
        Price = price;
        Capacity = capacity;
        Available = capacity;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public Money Price { get; private set; }
    public int Capacity { get; private set; }

    /// <summary>
    /// Units neither sold nor held by a Reservation. Orders change it with an atomic conditional UPDATE
    /// (ADR 0002), never through this entity.
    /// </summary>
    public int Available { get; private set; }
}
