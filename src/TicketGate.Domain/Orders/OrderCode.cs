using System.Security.Cryptography;

namespace TicketGate.Domain.Orders;

/// <summary>
/// The short code a Buyer reads and quotes: "TG-" and six characters without look-alikes (no 0/O, 1/I).
/// About a billion codes; the database keeps them unique and a clash just draws another.
/// </summary>
public static class OrderCode
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string New() => "TG-" + RandomNumberGenerator.GetString(Alphabet, 6);
}
