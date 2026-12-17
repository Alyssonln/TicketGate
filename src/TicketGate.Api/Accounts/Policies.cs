using Microsoft.AspNetCore.Authorization;
using TicketGate.Application.Accounts;

namespace TicketGate.Api.Accounts;

/// <summary>Authorization policies used by the controllers, one per role.</summary>
internal static class Policies
{
    public const string Admin = Roles.Admin;
    public const string Buyer = Roles.Buyer;

    public static void Add(AuthorizationOptions options)
    {
        options.AddPolicy(Admin, policy => policy.RequireRole(Roles.Admin));
        options.AddPolicy(Buyer, policy => policy.RequireRole(Roles.Buyer));
    }
}
