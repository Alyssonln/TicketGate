namespace TicketGate.Domain.Tickets;

/// <summary>Why a Ticket is not let in at the door; each one is told to the Administrator as it is.</summary>
public enum CheckInRefusal
{
    /// <summary>No Ticket has this code (or it is an old QR, since replaced).</summary>
    NotFound,

    /// <summary>The Ticket is for another Event.</summary>
    OtherEvent,

    /// <summary>It was already used, and when.</summary>
    AlreadyUsed,

    Cancelled,

    /// <summary>Its Buyer asked to cancel it and an Administrator has not decided yet.</summary>
    CancellationPending,

    /// <summary>Check-in has not opened yet (it opens some hours before the start).</summary>
    NotOpenYet,

    EventEnded,
}
