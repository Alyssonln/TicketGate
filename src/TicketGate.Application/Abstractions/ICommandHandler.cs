namespace TicketGate.Application.Abstractions;

/// <summary>A use case that changes state. Controllers depend on handlers directly (ADR 0001).</summary>
public interface ICommandHandler<in TCommand, TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken);
}
