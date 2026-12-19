using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Accounts;

/// <summary>A person with an account: the id is also the Buyer's id across the domain.</summary>
public sealed record Account(Guid Id, string Name, string Email, IReadOnlyList<string> Roles);

/// <summary>Port: accounts, passwords and the session (ASP.NET Core Identity with its cookie, ADR 0003).</summary>
public interface IAccountService
{
    /// <summary>Creates a Buyer account. Fails with a conflict when the e-mail is taken.</summary>
    Task<Result<Account>> RegisterBuyerAsync(string name, string email, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Checks the password and starts a session. Wrong e-mail and wrong password fail the same way;
    /// repeated failures lock the account for a while.
    /// </summary>
    Task<Result<Account>> PasswordSignInAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>Starts a session for an account that just proved who it is (e.g. right after registering).</summary>
    Task SignInAsync(Guid accountId, CancellationToken cancellationToken);

    Task SignOutAsync();

    Task<Account?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    Task<Account?> FindByEmailAsync(string email, CancellationToken cancellationToken);
}
