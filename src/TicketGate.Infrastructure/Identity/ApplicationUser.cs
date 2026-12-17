using Microsoft.AspNetCore.Identity;

namespace TicketGate.Infrastructure.Identity;

/// <summary>
/// An account (ASP.NET Core Identity). There is no Buyer table: the domain refers to a Buyer by this id.
/// The user name is the e-mail.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string Name { get; set; } = "";
}
