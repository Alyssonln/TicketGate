namespace TicketGate.Application.Abstractions;

/// <summary>
/// A use case that reads state without changing it. Controllers depend on handlers directly;
/// there is no mediator (ADR 0001).
/// </summary>
public interface IQueryHandler<in TQuery, TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken);
}
