using Bogus;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Application.Accounts;
using TicketGate.Application.Demo;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Events;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Identity;

namespace TicketGate.Infrastructure.Persistence.Seed;

/// <summary>
/// The demo's data (<c>Seed:Demo</c>): the catalog (<see cref="CatalogSeeder"/>) and about fifty fictitious Buyers
/// whose Orders are every Ticket the catalog shows as sold, with Check-ins at the Events already over and a few
/// cancellation requests waiting for an Administrator. Generated with Bogus (pt_BR) from a fixed seed, so every run
/// tells the same story; their addresses are under the reserved <c>.test</c> domain and they have no password.
/// Idempotent: does nothing once any Event exists; all of it is saved in one transaction.
/// </summary>
public static class DemoSeeder
{
    public const int BuyerCount = 50;

    public const string BuyerEmailDomain = "compradores.ticketgate.test";

    private const int RandomSeed = 20_261_219;

    /// <summary>How long before the last moment it could be placed an Order may have been: the sales chart's span.</summary>
    private static readonly TimeSpan SalesSpan = TimeSpan.FromDays(21);

    /// <summary>Why the demo's Buyers ask to cancel; some do not say.</summary>
    private static readonly string?[] CancellationReasons =
    [
        "Não vou conseguir ir nessa data.",
        "Comprei a mais por engano.",
        "Mudança de planos na viagem.",
        null,
    ];

    public static async Task SeedAsync(IServiceProvider services, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(clock);

        var db = services.GetRequiredService<TicketGateDbContext>();
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (await db.Events.AnyAsync(cancellationToken))
            {
                return;
            }

            await SeedInTransactionAsync(services, db, clock.GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private static async Task SeedInTransactionAsync(
        IServiceProvider services, TicketGateDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var faker = new Faker("pt_BR") { Random = new Randomizer(RandomSeed) };

        var sales = CatalogSeeder.Add(db, now);
        await db.SaveChangesAsync(cancellationToken);

        var buyers = await CreateBuyersAsync(users, faker, now);
        var admin = (await users.GetUsersInRoleAsync(Roles.Admin)).OrderBy(u => u.Id).FirstOrDefault();

        var history = new DemoHistory(services.GetRequiredService<ITicketTokens>());
        var owned = new Dictionary<(Guid BuyerId, Guid EventId), int>();
        var upcoming = new List<(Ticket Ticket, Event Event)>();

        foreach (var (@event, ticketType, units) in sales)
        {
            var left = units;
            while (left > 0)
            {
                var canBuy = buyers.Where(b => Owned(b.Id, @event) < @event.PurchaseLimit).ToList();
                if (canBuy.Count == 0)
                {
                    throw new InvalidOperationException($"The demo's Buyers cannot buy {units} of {@event.Name}: raise BuyerCount.");
                }

                var buyer = faker.PickRandom(canBuy);
                var quantity = Math.Min(left, Math.Min(faker.Random.Int(1, 4), @event.PurchaseLimit - Owned(buyer.Id, @event)));
                var tickets = history.Buy(buyer.Id, @event, ticketType, quantity, PlacedAt(@event, now, faker));
                owned[(buyer.Id, @event.Id)] = Owned(buyer.Id, @event) + quantity;
                left -= quantity;

                foreach (var ticket in tickets)
                {
                    if (@event.Schedule.EndsAt <= now)
                    {
                        // Most of the audience of an Event already over came in.
                        if (admin is not null && faker.Random.Bool(0.85f))
                        {
                            DemoHistory.CheckIn(ticket, @event, @event.Schedule.StartsAt.AddMinutes(-faker.Random.Int(5, 90)), admin.Id);
                        }
                    }
                    else if (@event.Schedule.StartsAt > now.AddDays(1))
                    {
                        upcoming.Add((ticket, @event));
                    }
                }
            }
        }

        foreach (var (ticket, @event) in faker.Random.ListItems(upcoming, 6))
        {
            history.AskToCancel(ticket, @event, faker.PickRandom(CancellationReasons), now.AddHours(-faker.Random.Int(1, 48)));
        }

        if (!await services.GetRequiredService<IDemoStore>().SaveAsync(history, cancellationToken))
        {
            throw new InvalidOperationException("The demo's sales do not fit the seeded stock.");
        }

        int Owned(Guid buyerId, Event @event) => owned.GetValueOrDefault((buyerId, @event.Id));
    }

    private static async Task<IReadOnlyList<ApplicationUser>> CreateBuyersAsync(
        UserManager<ApplicationUser> users, Faker faker, DateTimeOffset now)
    {
        var buyers = new List<ApplicationUser>();
        for (var i = 0; i < BuyerCount; i++)
        {
            var first = faker.Name.FirstName();
            var last = faker.Name.LastName();
            var email = $"{Slug(first)}.{Slug(last)}{i + 1}@{BuyerEmailDomain}";
            var buyer = new ApplicationUser
            {
                Id = Guid.CreateVersion7(now),
                Name = $"{first} {last}",
                UserName = email,
                Email = email,
            };

            // No password: nobody signs in as them.
            Ensure(await users.CreateAsync(buyer));
            Ensure(await users.AddToRoleAsync(buyer, Roles.Buyer));
            buyers.Add(buyer);
        }

        return buyers;
    }

    /// <summary>
    /// When an Order for <paramref name="event"/> may have been placed: in the <see cref="SalesSpan"/> before its sales
    /// closed, its start or now, whichever came first, and never before its sales opened.
    /// </summary>
    private static DateTimeOffset PlacedAt(Event @event, DateTimeOffset now, Faker faker)
    {
        var schedule = @event.Schedule;
        var last = new[] { now, schedule.SalesEndAt, schedule.StartsAt }.Min().AddHours(-1);
        var first = last - SalesSpan;
        if (schedule.SalesStartAt is { } opened && opened > first)
        {
            first = opened;
        }

        var placedAt = first + ((last - first) * faker.Random.Double());
        return new DateTimeOffset(placedAt.Ticks - (placedAt.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
    }

    /// <summary>A name as the local part of an address: lower case, no accents or spaces.</summary>
    private static string Slug(string name)
    {
        var decomposed = name.Normalize(System.Text.NormalizationForm.FormD);
        return new string([.. decomposed.Where(char.IsAsciiLetter).Select(char.ToLowerInvariant)]);
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Seeding a demo Buyer failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
