using Microsoft.AspNetCore.Identity;
using TicketGate.Application.Accounts;

namespace TicketGate.Infrastructure.Identity;

/// <summary>The roles are reference data, created by a migration: they exist in every database.</summary>
internal static class IdentityRoleSeed
{
    public static IdentityRole<Guid>[] All { get; } =
    [
        Role(new Guid("0193f1c0-0000-7000-8000-000000000001"), Roles.Admin),
        Role(new Guid("0193f1c0-0000-7000-8000-000000000002"), Roles.Buyer),
    ];

    private static IdentityRole<Guid> Role(Guid id, string name) => new()
    {
        Id = id,
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        // Fixed, so the model does not change on every build.
        ConcurrencyStamp = id.ToString(),
    };
}
