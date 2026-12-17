using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Tickets;

/// <summary>
/// Who will use the Ticket. A blank name clears it. <see cref="Cpf"/>: null keeps the current one (the Buyer only ever
/// sees it masked, so cannot send it back), blank removes it, anything else replaces it.
/// </summary>
public sealed record SetTicketHolderCommand(Guid TicketId, string? Name, string? Cpf);

/// <summary>
/// The Buyer says who will use one of their Tickets, until its Event starts. The CPF must have valid check digits;
/// it is kept whole and only ever shown masked.
/// </summary>
public sealed class SetTicketHolderHandler(
    ITicketRepository tickets,
    IEventRepository events,
    ITicketTokens tokens,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<SetTicketHolderCommand, Result<TicketView>>
{
    public async Task<Result<TicketView>> HandleAsync(SetTicketHolderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer names Holders.");
        if (await tickets.FindForBuyerAsync(command.TicketId, buyerId, cancellationToken) is not { } ticket)
        {
            return TicketFailures.TicketNotFound;
        }

        if (command.Name?.Trim() is { Length: > Ticket.MaxHolderNameLength })
        {
            return TicketFailures.Invalid("Name", $"O nome do titular pode ter no máximo {Ticket.MaxHolderNameLength} caracteres.");
        }

        Cpf? cpf = null;
        if (!string.IsNullOrWhiteSpace(command.Cpf) && !Cpf.TryParse(command.Cpf, out cpf))
        {
            return TicketFailures.Invalid("Cpf", "CPF inválido. Confira os números.");
        }

        if (command.Cpf is null)
        {
            cpf = ticket.HolderCpf;
        }

        if (ticket.Status != TicketStatus.Valid)
        {
            return TicketFailures.NotValid;
        }

        var @event = await events.FindAsync(ticket.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Ticket {ticket.Id} is gone.");
        if (clock.GetUtcNow() >= @event.Schedule.StartsAt)
        {
            return TicketFailures.EventStarted;
        }

        ticket.SetHolder(command.Name, cpf, @event, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await TicketViews.ForBuyerAsync(tickets, tokens, ticket.Id, buyerId, cancellationToken);
    }
}

public sealed record RegenerateTicketQrCommand(Guid TicketId);

/// <summary>
/// A new QR for a Valid Ticket whose current one may have leaked: the next QR version gets a new token, and only its
/// hash is kept, so the old token finds nothing from the moment this is saved.
/// </summary>
public sealed class RegenerateTicketQrHandler(
    ITicketRepository tickets, ITicketTokens tokens, IUnitOfWork unitOfWork, ICurrentUser currentUser)
    : ICommandHandler<RegenerateTicketQrCommand, Result<TicketView>>
{
    public async Task<Result<TicketView>> HandleAsync(RegenerateTicketQrCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer regenerates QRs.");
        if (await tickets.FindForBuyerAsync(command.TicketId, buyerId, cancellationToken) is not { } ticket)
        {
            return TicketFailures.TicketNotFound;
        }

        if (ticket.Status != TicketStatus.Valid)
        {
            return TicketFailures.NotValid;
        }

        ticket.RegenerateQr(tokens.TokenFor(ticket.Id, ticket.QrVersion + 1));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await TicketViews.ForBuyerAsync(tickets, tokens, ticket.Id, buyerId, cancellationToken);
    }
}

internal static class TicketViews
{
    public static async Task<TicketView> ForBuyerAsync(
        ITicketRepository tickets, ITicketTokens tokens, Guid ticketId, Guid buyerId, CancellationToken cancellationToken)
    {
        var listing = await tickets.FindListingForBuyerAsync(ticketId, buyerId, cancellationToken)
            ?? throw new InvalidOperationException($"Ticket {ticketId} is gone.");
        return TicketView.From(listing, tokens);
    }
}

/// <summary>The expected refusals of the Ticket use cases.</summary>
internal static class TicketFailures
{
    public static readonly Failure TicketNotFound = new(FailureKind.NotFound, "TicketNotFound", "Ingresso não encontrado.");

    public static readonly Failure NotValid =
        new(FailureKind.Conflict, "TicketNotValid", "Este ingresso não está mais válido: não dá para alterá-lo.");

    public static readonly Failure EventStarted =
        new(FailureKind.Conflict, "EventStarted", "O evento já começou: o titular não pode mais ser alterado.");

    public static Failure Invalid(string field, string message) => new(FailureKind.Validation, "InvalidHolder", message, field);
}
