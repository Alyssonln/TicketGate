using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Catalog;
using TicketGate.Application.Emails;
using TicketGate.Application.Tickets;
using TicketGate.Domain;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Demo;

public sealed record GetDemoSettingsQuery;

public sealed class GetDemoSettingsHandler(IOptions<DemoOptions> options) : IQueryHandler<GetDemoSettingsQuery, DemoSettings>
{
    public Task<DemoSettings> HandleAsync(GetDemoSettingsQuery query, CancellationToken cancellationToken)
    {
        var demo = options.Value;
        return Task.FromResult(new DemoSettings(demo.Enabled, demo.Enabled ? demo.FakeBankUrl : null));
    }
}

public sealed record StartDemoVisitorCommand;

/// <summary>
/// "Experimentar como Comprador": a Visitante of the recruiter's own (a Buyer nobody else signs in as), with a history
/// in every state (<see cref="DemoVisitorHistory"/>) and the e-mails that history would have sent, then signed in. The
/// daily reset deletes it with everything else.
/// </summary>
public sealed class StartDemoVisitorHandler(
    IAccountService accounts,
    IEventRepository events,
    IDemoStore store,
    ITicketTokens tokens,
    DemoEmails emails,
    IUnitOfWork unitOfWork,
    IOptions<DemoOptions> options,
    TimeProvider clock) : ICommandHandler<StartDemoVisitorCommand, Result<Account>>
{
    public async Task<Result<Account>> HandleAsync(StartDemoVisitorCommand command, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return DemoFailures.NotADemo;
        }

        var administrator = await accounts.FindByEmailAsync(options.Value.AdminEmail, cancellationToken);
        var visitor = await unitOfWork.InTransactionAsync<Result<Account>>(
            async token =>
            {
                var label = RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 4);
                var registered = await accounts.RegisterBuyerAsync(
                    $"Visitante {label}",
                    $"visitante-{Guid.CreateVersion7(clock.GetUtcNow()):N}@visitantes.ticketgate.test",
                    RandomNumberGenerator.GetHexString(32),
                    token);
                if (!registered.IsSuccess)
                {
                    return registered;
                }

                var history = new DemoHistory(tokens);
                if (administrator is not null)
                {
                    DemoVisitorHistory.Add(
                        history, registered.Value!.Id, administrator.Id, await events.ListPublishedWithTicketTypesAsync(token), clock.GetUtcNow());
                }

                // The catalog changed under it (another purchase took the last units): the Visitante starts with less.
                if (await store.SaveAsync(history, token))
                {
                    await emails.QueueAsync(history, token);
                    await unitOfWork.SaveChangesAsync(token);
                }

                return registered;
            },
            cancellationToken);

        if (visitor.IsSuccess)
        {
            await accounts.SignInAsync(visitor.Value!.Id, cancellationToken);
        }

        return visitor;
    }
}

public sealed record SignInAsDemoAdministratorCommand;

/// <summary>"Entrar como Administrador": the demo's shared Administrator, signed in without its password.</summary>
public sealed class SignInAsDemoAdministratorHandler(IAccountService accounts, IOptions<DemoOptions> options)
    : ICommandHandler<SignInAsDemoAdministratorCommand, Result<Account>>
{
    public async Task<Result<Account>> HandleAsync(SignInAsDemoAdministratorCommand command, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled
            || await accounts.FindByEmailAsync(options.Value.AdminEmail, cancellationToken) is not { } administrator
            || !administrator.Roles.Contains(Roles.Admin))
        {
            return DemoFailures.NotADemo;
        }

        await accounts.SignInAsync(administrator.Id, cancellationToken);
        return administrator;
    }
}

/// <summary>An e-mail as the demo's in-app inbox shows it.</summary>
public sealed record DemoEmail(
    Guid Id, EmailKind Kind, string To, string Subject, string Html, DateTimeOffset QueuedAt, DateTimeOffset? SentAt);

public sealed record ListDemoInboxQuery;

/// <summary>"E-mails recebidos (demo)": what the outbox holds for the signed-in Buyer, newest first.</summary>
public sealed class ListDemoInboxHandler(IEmailOutbox outbox, ICurrentUser currentUser, IOptions<DemoOptions> options)
    : IQueryHandler<ListDemoInboxQuery, Result<DemoEmail[]>>
{
    public async Task<Result<DemoEmail[]>> HandleAsync(ListDemoInboxQuery query, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return DemoFailures.NotADemo;
        }

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer reads their inbox.");
        var emails = await outbox.ListForRecipientAsync(buyerId, cancellationToken);
        return emails.Reverse().Select(e => new DemoEmail(e.Id, e.Kind, e.To, e.Subject, e.HtmlBody, e.CreatedAt, e.SentAt)).ToArray();
    }
}

/// <summary>
/// Queues the e-mails a demo history would have sent as it happened, through the same handlers (and templates) as the
/// running platform. Not through the dispatcher: its other handlers (issuing Tickets) already did their part in it.
/// </summary>
public sealed class DemoEmails(
    EmailWhenOrderPlaced placed,
    EmailWhenOrderPaid paid,
    EmailWhenOrderExpired expired,
    EmailWhenRefundCompleted refunded,
    EmailWhenCancellationDecided decided)
{
    public async Task QueueAsync(DemoHistory history, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(history);

        IEnumerable<IDomainEvent> facts =
        [
            .. history.Orders.SelectMany(o => o.DomainEvents),
            .. history.CancellationRequests.SelectMany(r => r.DomainEvents),
            .. history.Refunds.SelectMany(r => r.DomainEvents),
        ];
        foreach (var fact in facts)
        {
            await (fact switch
            {
                OrderPlaced e => placed.HandleAsync(e, cancellationToken),
                OrderPaid e => paid.HandleAsync(e, cancellationToken),
                OrderExpired e => expired.HandleAsync(e, cancellationToken),
                RefundCompleted e => refunded.HandleAsync(e, cancellationToken),
                CancellationRequestDecided e => decided.HandleAsync(e, cancellationToken),
                _ => Task.CompletedTask,
            });
        }
    }
}

internal static class DemoFailures
{
    public static readonly Failure NotADemo = new(FailureKind.NotFound, "NotADemo", "Isso só existe na demonstração.");
}
