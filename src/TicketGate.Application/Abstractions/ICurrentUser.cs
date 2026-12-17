namespace TicketGate.Application.Abstractions;

/// <summary>
/// Port: who is making the request. Handlers use it to check ownership (another Buyer's resource is a 404),
/// and the Buyer's id is this user's id.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The signed-in user's id; null for an anonymous request.</summary>
    Guid? Id { get; }

    bool IsInRole(string role);
}
