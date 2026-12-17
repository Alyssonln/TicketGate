using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Accounts;

public sealed record RegisterBuyerCommand(string Name, string Email, string Password);

/// <summary>Public sign-up: creates a Buyer (no e-mail confirmation) and signs them in.</summary>
public sealed class RegisterBuyerHandler(IAccountService accounts) : ICommandHandler<RegisterBuyerCommand, Result<Account>>
{
    public async Task<Result<Account>> HandleAsync(RegisterBuyerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var registered = await accounts.RegisterBuyerAsync(
            command.Name.Trim(), command.Email.Trim(), command.Password, cancellationToken);
        if (registered.IsSuccess)
        {
            await accounts.SignInAsync(registered.Value.Id, cancellationToken);
        }

        return registered;
    }
}

public sealed record SignInCommand(string Email, string Password);

public sealed class SignInHandler(IAccountService accounts) : ICommandHandler<SignInCommand, Result<Account>>
{
    public Task<Result<Account>> HandleAsync(SignInCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return accounts.PasswordSignInAsync(command.Email.Trim(), command.Password, cancellationToken);
    }
}

public sealed record SignOutCommand;

public sealed class SignOutHandler(IAccountService accounts) : ICommandHandler<SignOutCommand, Result>
{
    public async Task<Result> HandleAsync(SignOutCommand command, CancellationToken cancellationToken)
    {
        await accounts.SignOutAsync();
        return Result.Success();
    }
}

public sealed record GetCurrentAccountQuery;

/// <summary>"Me": the signed-in account, or null for an anonymous request.</summary>
public sealed class GetCurrentAccountHandler(ICurrentUser currentUser, IAccountService accounts)
    : IQueryHandler<GetCurrentAccountQuery, Account?>
{
    public async Task<Account?> HandleAsync(GetCurrentAccountQuery query, CancellationToken cancellationToken) =>
        currentUser.Id is { } id ? await accounts.FindAsync(id, cancellationToken) : null;
}
