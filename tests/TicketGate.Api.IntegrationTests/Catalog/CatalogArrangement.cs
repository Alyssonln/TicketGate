using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain;
using TicketGate.Domain.Events;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Api.IntegrationTests.Catalog;

/// <summary>
/// Puts Events in the database through the domain, quicker than the Admin API for catalog tests (whose subject is
/// the catalog, not how Events are made). Stock changes go through SQL, as Orders will (ADR 0002).
/// </summary>
internal sealed class CatalogArrangement(TicketGateApiFactory api)
{
    public static DateTimeOffset Now => TicketGateApiFactory.InitialTime;

    public async Task<Event> AddEventAsync(
        string name = "Festival Aurora",
        string description = "",
        EventCategory category = EventCategory.Shows,
        string venue = "Arena Pacaembu",
        string city = "São Paulo",
        string state = "SP",
        string timeZone = "America/Sao_Paulo",
        DateTimeOffset? startsAt = null,
        TimeSpan? duration = null,
        DateTimeOffset? salesStartAt = null,
        DateTimeOffset? salesEndAt = null,
        int purchaseLimit = Event.DefaultPurchaseLimit,
        bool published = true,
        params (string Name, decimal Price, int Capacity)[] ticketTypes)
    {
        var start = startsAt ?? Now.AddDays(30);
        var @event = Event.CreateDraft(
            name,
            description,
            category,
            new EventVenue(venue, city, state),
            EventSchedule.Create(timeZone, start, start + (duration ?? TimeSpan.FromHours(4)), salesStartAt, salesEndAt),
            purchaseLimit,
            Now.AddDays(-90));

        foreach (var (typeName, price, capacity) in ticketTypes.Length > 0 ? ticketTypes : [("Pista", 180m, 100)])
        {
            @event.AddTicketType(typeName, Money.Brl(price), capacity, Now.AddDays(-90));
        }

        if (published)
        {
            // The image itself is not stored: the catalog only hands out its id.
            @event.SetCover(Guid.CreateVersion7());
            @event.Publish();
        }

        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketGateDbContext>();
        db.Add(@event);
        await db.SaveChangesAsync();
        return @event;
    }

    /// <summary>Simulates sales: leaves only <paramref name="available"/> units of the Ticket Type.</summary>
    public async Task SetAvailableAsync(TicketType ticketType, int available)
    {
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketGateDbContext>();
        await db.Set<TicketType>()
            .Where(t => t.Id == ticketType.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Available, available));
    }
}
