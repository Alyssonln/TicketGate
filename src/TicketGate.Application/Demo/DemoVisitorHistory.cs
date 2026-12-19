using TicketGate.Domain.Events;

namespace TicketGate.Application.Demo;

/// <summary>
/// The history a Visitante starts with, so every screen has something to show: Tickets to come (one with a Holder),
/// Tickets used at an Event already over, a cancellation waiting for a decision, one approved with its Devolução
/// completed, and an Order that expired unpaid. Built on the published catalog as it is now; a scenario the catalog
/// cannot hold (no Event of that kind, too few Tickets left) is left out. A Visitante only buys where plenty is left
/// (<see cref="KeptForOthers"/>), so no Visitante changes what the next one finds (an Event almost sold out stays so).
/// </summary>
public static class DemoVisitorHistory
{
    public const string HolderName = "Carla Mendes";

    /// <summary>Units a Ticket Type must still have after a Visitante's purchase for them to buy there.</summary>
    public const int KeptForOthers = 20;

    public static void Add(
        DemoHistory history, Guid visitorId, Guid administratorId, IReadOnlyList<Event> catalog, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(catalog);

        var upcoming = catalog
            .Where(e => e.SalesStatusAt(now) == SalesStatus.Open && e.Schedule.StartsAt > now.AddDays(2))
            .OrderBy(e => e.Schedule.StartsAt)
            .ToList();
        var past = catalog.Where(e => e.Schedule.EndsAt < now).OrderByDescending(e => e.Schedule.StartsAt).ToList();

        // Tickets to come, one of them for someone else.
        if (Pick(upcoming, 0, 2) is var (toCome, toComeType))
        {
            var tickets = history.Buy(visitorId, toCome, toComeType, 2, now.AddDays(-2));
            DemoHistory.NameHolder(tickets[0], toCome, HolderName, cpf: null, now.AddDays(-2).AddHours(1));
            history.PlaceAndLetExpire(visitorId, toCome, toComeType, 1, now.AddDays(-1));
        }

        // A cancellation the Administrator has yet to decide.
        if (Pick(upcoming, 1, 1) is var (pending, pendingType))
        {
            var ticket = history.Buy(visitorId, pending, pendingType, 1, now.AddDays(-5))[0];
            history.AskToCancel(ticket, pending, "Não vou conseguir ir nessa data.", now.AddDays(-1));
        }

        // A cancellation approved, its price given back.
        if (Pick(upcoming, 2, 2) is var (approved, approvedType))
        {
            var ticket = history.Buy(visitorId, approved, approvedType, 2, now.AddDays(-8))[0];
            var request = history.AskToCancel(ticket, approved, "Comprei um a mais por engano.", now.AddDays(-6));
            history.Approve(request, ticket, administratorId, now.AddDays(-5), now.AddDays(-5).AddHours(2));
        }

        // An Event already over, where both Tickets came in.
        if (Pick(past, 0, 2) is var (over, overType))
        {
            var startsAt = over.Schedule.StartsAt;
            foreach (var ticket in history.Buy(visitorId, over, overType, 2, startsAt.AddDays(-7)))
            {
                DemoHistory.CheckIn(ticket, over, startsAt.AddMinutes(-30), administratorId);
            }
        }
    }

    /// <summary>
    /// The <paramref name="index"/>-th Event (wrapping around), with its cheapest Ticket Type that keeps
    /// <see cref="KeptForOthers"/> units once <paramref name="units"/> are taken; null when there is none.
    /// </summary>
    private static (Event Event, TicketType TicketType)? Pick(List<Event> events, int index, int units)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var @event = events[(index + i) % events.Count];
            if (@event.TicketTypes.Where(t => t.Available >= units + KeptForOthers).MinBy(t => t.Price.Amount) is { } type)
            {
                return (@event, type);
            }
        }

        return null;
    }
}
