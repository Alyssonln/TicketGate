using Microsoft.AspNetCore.Identity;
using TicketGate.Application.Accounts;

namespace TicketGate.Infrastructure.Identity;

/// <summary>
/// The only way an Administrator comes to exist (there is no promotion screen). Idempotent: an existing
/// account with this e-mail is kept, and made an Administrator if it was not one.
/// </summary>
public static class AccountSeeder
{
    public static async Task SeedAdminAsync(
        UserManager<ApplicationUser> users,
        TimeProvider clock,
        string name,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(clock);

        var admin = await users.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                Id = Guid.CreateVersion7(clock.GetUtcNow()),
                Name = name,
                UserName = email,
                Email = email,
            };
            Ensure(await users.CreateAsync(admin, password));
        }

        if (!await users.IsInRoleAsync(admin, Roles.Admin))
        {
            Ensure(await users.AddToRoleAsync(admin, Roles.Admin));
        }
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Seeding the Admin failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
