using Microsoft.Extensions.DependencyInjection;
using TicketGate.Domain;

namespace TicketGate.Application.Abstractions;

/// <summary>Reacts to a domain event, inside the transaction that records it.</summary>
#pragma warning disable CA1711 // It handles domain events; it is no .NET event handler delegate.
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}
#pragma warning restore CA1711

/// <summary>
/// Hands each domain event to its handlers, in-process and in the caller's transaction (spec #22): what they
/// change is committed, or rolled back, together with what raised the event.
/// </summary>
public sealed class DomainEventDispatcher(IServiceProvider services)
{
    public async Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        foreach (var domainEvent in domainEvents.ToList())
        {
            var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
            var handle = handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.HandleAsync))!;
            foreach (var handler in services.GetServices(handlerType))
            {
                await (Task)handle.Invoke(handler, [domainEvent, cancellationToken])!;
            }
        }
    }
}
