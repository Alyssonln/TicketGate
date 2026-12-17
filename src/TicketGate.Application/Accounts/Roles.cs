namespace TicketGate.Application.Accounts;

/// <summary>
/// Buyers register themselves; Administrators exist only through the seed (there is no promotion screen).
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Buyer = "Buyer";
}
