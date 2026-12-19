using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;

namespace TicketGate.Infrastructure.Identity;

/// <summary>Accounts on ASP.NET Core Identity; the session is Identity's cookie (ADR 0003).</summary>
internal sealed class IdentityAccountService(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    TimeProvider clock) : IAccountService
{
    /// <summary>The session survives closing the browser (until it expires).</summary>
    private const bool PersistentSession = true;

    private static readonly Failure InvalidCredentials = new(
        FailureKind.Unauthorized, "InvalidCredentials", "E-mail ou senha incorretos.");

    private static readonly Failure LockedOut = new(
        FailureKind.Locked, "LockedOut", "Muitas tentativas erradas. Sua conta foi bloqueada por alguns minutos.");

    public async Task<Result<Account>> RegisterBuyerAsync(
        string name, string email, string password, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(clock.GetUtcNow()),
            Name = name,
            UserName = email,
            Email = email,
        };

        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return ToFailure(created.Errors);
        }

        var addedToRole = await users.AddToRoleAsync(user, Roles.Buyer);
        if (!addedToRole.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not make the new account a Buyer: " + string.Join("; ", addedToRole.Errors.Select(e => e.Description)));
        }

        return new Account(user.Id, user.Name, email, [Roles.Buyer]);
    }

    public async Task<Result<Account>> PasswordSignInAsync(
        string email, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            return InvalidCredentials;
        }

        var signedIn = await signIn.PasswordSignInAsync(user, password, PersistentSession, lockoutOnFailure: true);
        if (signedIn.IsLockedOut)
        {
            return LockedOut;
        }

        if (!signedIn.Succeeded)
        {
            return InvalidCredentials;
        }

        return await ToAccountAsync(user);
    }

    public async Task SignInAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(accountId.ToString())
            ?? throw new InvalidOperationException($"Account {accountId} does not exist.");
        await signIn.SignInAsync(user, PersistentSession);
    }

    public Task SignOutAsync() => signIn.SignOutAsync();

    public async Task<Account?> FindAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var user = await users.Users.SingleOrDefaultAsync(u => u.Id == accountId, cancellationToken);
        return user is null ? null : await ToAccountAsync(user);
    }

    public async Task<Account?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        return user is null ? null : await ToAccountAsync(user);
    }

    private async Task<Account> ToAccountAsync(ApplicationUser user) =>
        new(user.Id, user.Name, user.Email!, [.. (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal)]);

    /// <summary>Identity's errors, as the failures a Buyer can act on.</summary>
    private static Failure ToFailure(IEnumerable<IdentityError> errors)
    {
        var error = errors.First();
        return error.Code switch
        {
            nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName) =>
                new Failure(FailureKind.Conflict, "EmailTaken", "Já existe uma conta com este e-mail.", "Email"),
            nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName) =>
                new Failure(FailureKind.Validation, "InvalidEmail", "Informe um e-mail válido.", "Email"),
            _ when error.Code.StartsWith("Password", StringComparison.Ordinal) =>
                new Failure(FailureKind.Validation, error.Code, "A senha precisa ter pelo menos 8 caracteres.", "Password"),
            _ => new Failure(FailureKind.Validation, error.Code, error.Description),
        };
    }
}
