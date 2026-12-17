using Microsoft.EntityFrameworkCore;
using TicketGate.Domain;
using TicketGate.Domain.Events;
using TicketGate.Infrastructure.Images;

namespace TicketGate.Infrastructure.Persistence.Seed;

/// <summary>
/// Sample published Events for development, dated relative to today so the catalog never looks stale:
/// on sale, almost sold out, sold out, sales opening soon, sales closed, happening now and already over.
/// Idempotent: does nothing once any Event exists. Covers are generated gradients (<see cref="SeedCovers"/>);
/// the full demo seed (Buyers, Orders) comes later.
/// </summary>
public static class CatalogSeeder
{
    public static async Task SeedAsync(TicketGateDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);

        if (await db.Events.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        var simulatedStock = new List<(TicketType TicketType, int Available)>();

        Event Add(
            string name,
            string description,
            EventCategory category,
            EventVenue venue,
            EventSchedule schedule,
            params (string Name, decimal Price, int Capacity, int Available)[] ticketTypes)
        {
            var @event = Event.CreateDraft(name, description, category, venue, schedule, Event.DefaultPurchaseLimit, now);
            foreach (var (typeName, price, capacity, available) in ticketTypes)
            {
                var ticketType = @event.AddTicketType(typeName, Money.Brl(price), capacity, now);
                if (available != capacity)
                {
                    simulatedStock.Add((ticketType, available));
                }
            }

            var cover = ImageRecord.Create("image/png", SeedCovers.Gradient(db.ChangeTracker.Entries<Event>().Count()), now);
            db.Images.Add(cover);
            @event.SetCover(cover.Id);
            @event.Publish();
            db.Events.Add(@event);
            return @event;
        }

        Add(
            "Festival Aurora",
            "Uma noite inteira de pop e MPB a céu aberto.\nLine-up: Ana Vitória, Banda Maré Alta e DJ Lumi.",
            EventCategory.Shows,
            new EventVenue("Arena Paulista", "São Paulo", "SP"),
            Schedule("America/Sao_Paulo", days: 20, hour: 21, hours: 5),
            ("Pista", 180m, 500, 140), ("VIP", 420m, 80, 22), ("Meia", 90m, 200, 31));

        Add(
            "Noite de Jazz no Rio Negro",
            "Quarteto Igarapé convida Lia Sax para um repertório de standards e jazz amazônico.",
            EventCategory.Shows,
            new EventVenue("Teatro do Rio Negro", "Manaus", "AM"),
            Schedule("America/Manaus", days: 12, hour: 20, hours: 3),
            ("Plateia", 120m, 150, 0), ("Camarote", 250m, 30, 4));

        Add(
            "Clássico do Nordeste",
            "Leões do Capibaribe x Tubarões do Atlântico pela final do regional.",
            EventCategory.Sports,
            new EventVenue("Arena Capibaribe", "Recife", "PE"),
            Schedule("America/Recife", days: 9, hour: 16, hours: 2),
            ("Arquibancada", 60m, 2000, 700), ("Cadeira", 120m, 800, 350));

        Add(
            "Riso Solto",
            "Stand-up com Duda Ferraz e convidados. Classificação: 16 anos.",
            EventCategory.TheaterAndComedy,
            new EventVenue("Teatro da Baía", "Salvador", "BA"),
            Schedule("America/Bahia", days: 40, hour: 19, hours: 2, salesOpenInDays: 5),
            ("Inteira", 80m, 300, 300), ("Meia", 40m, 100, 100));

        Add(
            "Rock na Praça",
            "As bandas independentes de BH num palco só.",
            EventCategory.Shows,
            new EventVenue("Praça da Liberdade", "Belo Horizonte", "MG"),
            Schedule("America/Sao_Paulo", days: 6, hour: 16, hours: 6),
            ("Pista", 60m, 1000, 0));

        Add(
            "Maratona do Acre",
            "42 km pelas margens do Rio Acre. Kit com camiseta e medalha.",
            EventCategory.Sports,
            new EventVenue("Parque da Maternidade", "Rio Branco", "AC"),
            Schedule("America/Rio_Branco", days: 25, hour: 6, hours: 6),
            ("Corrida 42 km", 45m, 300, 260), ("Corrida 10 km", 30m, 500, 310));

        Add(
            "Comédia na Orla",
            "Esquetes e improviso à beira-mar.",
            EventCategory.TheaterAndComedy,
            new EventVenue("Teatro Beira-Mar", "Fortaleza", "CE"),
            Schedule("America/Fortaleza", days: 3, hour: 20, hours: 2, salesClosedDaysAgo: 1),
            ("Plateia", 70m, 250, 90));

        var startedAnHourAgo = TruncateToHour(now).AddHours(-1);
        Add(
            "Sunset Eletrônico",
            "Do pôr do sol à madrugada, com DJs nacionais. Ingressos na porta enquanto durar.",
            EventCategory.Shows,
            new EventVenue("Mirante da Urca", "Rio de Janeiro", "RJ"),
            EventSchedule.Create(
                "America/Sao_Paulo", startedAnHourAgo, startedAnHourAgo.AddHours(6), salesEndAt: startedAnHourAgo.AddHours(6)),
            ("Pista", 150m, 400, 57));

        Add(
            "Vôlei de Praia: Etapa Floripa",
            "Duplas da elite nacional na areia de Jurerê.",
            EventCategory.Sports,
            new EventVenue("Arena Jurerê", "Florianópolis", "SC"),
            Schedule("America/Sao_Paulo", days: 15, hour: 10, hours: 8),
            ("Arquibancada", 50m, 1200, 1100));

        Add(
            "Concerto de Fim de Ano",
            "Orquestra Sinfônica do Pantanal.",
            EventCategory.Shows,
            new EventVenue("Teatro do Cerrado", "Cuiabá", "MT"),
            Schedule("America/Cuiaba", days: -3, hour: 20, hours: 2),
            ("Plateia", 100m, 300, 12));

        await db.SaveChangesAsync(cancellationToken);

        // Stock only ever moves through conditional SQL (ADR 0002); sales are simulated the same way.
        foreach (var (ticketType, available) in simulatedStock)
        {
            await db.Set<TicketType>()
                .Where(t => t.Id == ticketType.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(t => t.Available, available), cancellationToken);
        }

        EventSchedule Schedule(
            string timeZoneId, int days, int hour, int hours, int? salesOpenInDays = null, int? salesClosedDaysAgo = null)
        {
            var startsAt = AtLocalTime(now, timeZoneId, days, hour);
            return EventSchedule.Create(
                timeZoneId,
                startsAt,
                startsAt.AddHours(hours),
                salesOpenInDays is { } open ? AtLocalTime(now, timeZoneId, open, 12) : null,
                salesClosedDaysAgo is { } closed ? AtLocalTime(now, timeZoneId, -closed, 12) : null);
        }
    }

    /// <summary>The given hour, <paramref name="days"/> days from today, on the venue's clock.</summary>
    private static DateTimeOffset AtLocalTime(DateTimeOffset now, string timeZoneId, int days, int hour)
    {
        var zone = BrazilianTimeZones.Find(timeZoneId);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var local = today.AddDays(days).AddHours(hour);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static DateTimeOffset TruncateToHour(DateTimeOffset instant) =>
        new(instant.Year, instant.Month, instant.Day, instant.Hour, 0, 0, instant.Offset);
}
