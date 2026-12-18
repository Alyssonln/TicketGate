using System.Globalization;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Auditing;
using TicketGate.Application.Catalog;
using TicketGate.Application.Images;
using TicketGate.Application.Orders;
using TicketGate.Domain;
using TicketGate.Domain.Events;

namespace TicketGate.Application.Admin;

public sealed record CreateEventDraftCommand(EventForm Form);

/// <summary>Creates a draft Event, with the Ticket Types typed in the same form.</summary>
public sealed class CreateEventDraftHandler(
    IEventRepository events, IAuditLog audit, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<CreateEventDraftCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(CreateEventDraftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var form = command.Form;
        var valid = ValidEventForm.From(form);
        if (!valid.IsSuccess)
        {
            return valid.Failure!;
        }

        var now = clock.GetUtcNow();
        var @event = Event.CreateDraft(
            form.Name, form.Description, form.Category, valid.Value.Venue, valid.Value.Schedule, form.PurchaseLimit, now);
        if (TicketTypeChanges.Apply(@event, form.TicketTypes, now) is { } invalid)
        {
            return invalid;
        }

        events.Add(@event);
        audit.Record(AuditTrail.Entry(currentUser, now, AuditActions.EventCreated, @event.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return @event.Id;
    }
}

public sealed record EditEventDetailsCommand(Guid Id, EventForm Form);

/// <summary>
/// Replaces an Event's details and Ticket Types with what the form holds, without breaking what Buyers bought: once
/// an Order is paid its date, time, time zone and venue stay; a Ticket Type with Orders stays; a capacity never drops
/// below what is sold or reserved, and moves by a delta the database computes, so Orders placed meanwhile keep their
/// units. A new price is for new Orders only (each Order froze its own). Recorded with what changed.
/// </summary>
public sealed class EditEventDetailsHandler(
    IEventRepository events,
    IOrderRepository orders,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<EditEventDetailsCommand, Result>
{
    public async Task<Result> HandleAsync(EditEventDetailsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var valid = ValidEventForm.From(command.Form);
        if (!valid.IsSuccess)
        {
            return Result.Fail(valid.Failure!);
        }

        try
        {
            var failure = await unitOfWork.InTransactionAsync(
                token => EditAsync(command, valid.Value, token), cancellationToken);
            return failure is null ? Result.Success() : Result.Fail(failure);
        }
        catch (CapacityTakenException taken)
        {
            // Thrown inside the work so the capacities already set roll back with it.
            return Result.Fail(TicketTypeChanges.CapacityBelowTaken(taken.Index, taken.Taken));
        }
    }

    /// <summary>Checks everything before writing anything, so a refusal leaves the Event as it was.</summary>
    private async Task<Failure?> EditAsync(EditEventDetailsCommand command, ValidEventForm valid, CancellationToken token)
    {
        if (await events.FindAsync(command.Id, token) is not { } @event)
        {
            return AdminFailures.EventNotFound;
        }

        var form = command.Form;
        if (@event.MovesDateOrVenue(valid.Venue, valid.Schedule) && await orders.HasPaidOrdersAsync(@event.Id, token))
        {
            return AdminFailures.ScheduleLocked;
        }

        var before = EventChanges.Snapshot(@event);
        var now = clock.GetUtcNow();
        @event.UpdateDetails(form.Name, form.Description, form.Category, valid.Venue, valid.Schedule, form.PurchaseLimit);
        var ordered = await orders.ListOrderedTicketTypesAsync(@event.Id, token);
        if (TicketTypeChanges.Apply(@event, form.TicketTypes, now, ordered) is { } invalid)
        {
            return invalid;
        }

        // Capacities are not saved with the Event (EF ignores them once created): each moves by its own conditional
        // UPDATE, in Ticket Type id order like an Order takes its units, so the two never wait on each other in a cycle.
        var resized = form.TicketTypes
            .Select((wanted, index) => (wanted, index))
            .Where(t => t.wanted.Id is { } id && before.TicketTypes.TryGetValue(id, out var was) && was.Capacity != t.wanted.Capacity)
            .OrderBy(t => t.wanted.Id);
        foreach (var (wanted, index) in resized)
        {
            if (await events.SetTicketTypeCapacityAsync(wanted.Id!.Value, wanted.Capacity, token) is { } taken)
            {
                throw new CapacityTakenException(index, taken);
            }
        }

        audit.Record(AuditTrail.Entry(
            currentUser, now, AuditActions.EventUpdated, @event.Id, EventChanges.Describe(before, EventChanges.Snapshot(@event))));
        await unitOfWork.SaveChangesAsync(token);
        return null;
    }
}

public sealed record UnpublishEventToDraftCommand(Guid Id);

/// <summary>
/// Takes an Event off the catalog, a draft again, while nobody has ordered from it; once anyone has (whatever became
/// of the Order), it stays published. A draft stays as it is.
/// </summary>
public sealed class UnpublishEventToDraftHandler(
    IEventRepository events, IAuditLog audit, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<UnpublishEventToDraftCommand, Result>
{
    public async Task<Result> HandleAsync(UnpublishEventToDraftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var failure = await unitOfWork.InTransactionAsync<Failure?>(
            async token =>
            {
                if (await events.FindAsync(command.Id, token) is not { } @event)
                {
                    return AdminFailures.EventNotFound;
                }

                if (@event.Status == EventStatus.Draft)
                {
                    return null;
                }

                // The conditional UPDATE is the check: no Order placed for the Event, at the moment it runs.
                if (!await events.UnpublishAsync(@event.Id, token))
                {
                    return AdminFailures.EventHasOrders;
                }

                // The same transition in the domain, so the Event saved below says what the database now holds.
                @event.Unpublish();

                audit.Record(AuditTrail.Entry(currentUser, clock.GetUtcNow(), AuditActions.EventUnpublished, @event.Id));
                await unitOfWork.SaveChangesAsync(token);
                return null;
            },
            cancellationToken);
        return failure is null ? Result.Success() : Result.Fail(failure);
    }
}

public sealed record SetEventCoverCommand(Guid EventId, byte[] Content);

/// <summary>Stores an uploaded JPEG, PNG or WebP of up to 2 MB as the Event's cover, dropping the previous one.</summary>
public sealed class SetEventCoverHandler(
    IEventRepository events,
    IImageStorage images,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<SetEventCoverCommand, Result>
{
    public async Task<Result> HandleAsync(SetEventCoverCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.Content.Length > ImageFormats.MaxCoverBytes)
        {
            return Result.Fail(InvalidFile("A imagem de capa pode ter no máximo 2 MB."));
        }

        if (ImageFormats.Detect(command.Content) is not { } contentType)
        {
            return Result.Fail(InvalidFile("Envie uma imagem JPEG, PNG ou WebP."));
        }

        var @event = await events.FindAsync(command.EventId, cancellationToken);
        if (@event is null)
        {
            return Result.Fail(AdminFailures.EventNotFound);
        }

        var now = clock.GetUtcNow();
        var previous = @event.CoverImageId;
        @event.SetCover(images.Add(contentType, command.Content, now));
        if (previous is { } previousId)
        {
            images.Remove(previousId);
        }

        audit.Record(AuditTrail.Entry(currentUser, now, AuditActions.EventCoverChanged, @event.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static Failure InvalidFile(string message) => new(FailureKind.Validation, "InvalidCover", message, "File");
}

public sealed record PublishEventDraftCommand(Guid Id);

/// <summary>Shows the Event to Buyers, or explains what it still lacks. Publishing it again changes nothing.</summary>
public sealed class PublishEventDraftHandler(
    IEventRepository events, IAuditLog audit, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<PublishEventDraftCommand, Result>
{
    public async Task<Result> HandleAsync(PublishEventDraftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var @event = await events.FindAsync(command.Id, cancellationToken);
        if (@event is null)
        {
            return Result.Fail(AdminFailures.EventNotFound);
        }

        if (@event.Status == EventStatus.Published)
        {
            return Result.Success();
        }

        if (@event.MissingForPublication.Count > 0)
        {
            return Result.Fail(new Failure(
                FailureKind.Unprocessable,
                "EventNotReadyToPublish",
                $"Para publicar, falta: {Describe(@event.MissingForPublication)}."));
        }

        @event.Publish();
        audit.Record(AuditTrail.Entry(currentUser, clock.GetUtcNow(), AuditActions.EventPublished, @event.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static string Describe(IReadOnlyList<PublicationRequirement> missing)
    {
        var parts = missing.Select(requirement => requirement switch
        {
            PublicationRequirement.TicketType => "ao menos um Tipo de Ingresso",
            PublicationRequirement.Cover => "a imagem de capa",
            _ => throw new ArgumentOutOfRangeException(nameof(missing), requirement, null),
        }).ToList();

        return parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts[..^1])} e {parts[^1]}";
    }
}

internal static class AdminFailures
{
    public static readonly Failure EventNotFound = new(FailureKind.NotFound, "EventNotFound", "Evento não encontrado.");

    public static readonly Failure ScheduleLocked = new(
        FailureKind.Conflict,
        "EventScheduleLocked",
        "Data, horário, fuso e local não podem mais mudar: o evento já tem pedidos pagos.");

    public static readonly Failure EventHasOrders = new(
        FailureKind.Conflict,
        "EventHasOrders",
        "O evento já tem pedidos e não pode ser despublicado.");
}

internal static class AuditTrail
{
    public static AuditEntry Entry(
        ICurrentUser currentUser, DateTimeOffset now, string action, Guid subjectId, string? detail = null) =>
        new(
            Guid.CreateVersion7(now),
            now,
            currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator changes Events."),
            action,
            subjectId,
            detail);
}

/// <summary>
/// Makes an Event's Ticket Types match the form: listed ones are updated, new ones (no id) added, the rest removed.
/// Everything is checked before anything changes. A Ticket Type some Order has items of (<c>ordered</c>) stays.
/// </summary>
internal static class TicketTypeChanges
{
    public static Failure? Apply(
        Event @event, IReadOnlyList<TicketTypeForm> wanted, DateTimeOffset now, IReadOnlySet<Guid>? ordered = null)
    {
        var existing = @event.TicketTypes.ToDictionary(t => t.Id);
        var seen = new HashSet<Guid>();
        for (var i = 0; i < wanted.Count; i++)
        {
            if (wanted[i].Id is not { } id)
            {
                continue;
            }

            if (!existing.TryGetValue(id, out var ticketType) || !seen.Add(id))
            {
                return Invalid($"TicketTypes[{i}].Id", "Esse tipo de ingresso não é deste evento.");
            }

            // What the Event was loaded with; the database checks it again as it moves the capacity.
            if (wanted[i].Capacity < ticketType.Capacity - ticketType.Available)
            {
                return CapacityBelowTaken(i, ticketType.Capacity - ticketType.Available);
            }
        }

        if (@event.Status == EventStatus.Published && wanted.Count == 0)
        {
            return Invalid("TicketTypes", "Um evento publicado precisa de ao menos um tipo de ingresso.");
        }

        var removed = existing.Keys.Except(seen).ToList();
        foreach (var id in removed.Where(id => ordered is not null && ordered.Contains(id)))
        {
            return new Failure(
                FailureKind.Conflict,
                "TicketTypeHasOrders",
                $"O tipo de ingresso “{existing[id].Name}” já tem pedidos e não pode ser removido.");
        }

        // Add first, so a published Event never passes through having no Ticket Type.
        foreach (var ticketType in wanted)
        {
            if (ticketType.Id is { } id)
            {
                @event.UpdateTicketType(id, ticketType.Name, Money.Brl(ticketType.Price), ticketType.Capacity);
            }
            else
            {
                @event.AddTicketType(ticketType.Name, Money.Brl(ticketType.Price), ticketType.Capacity, now);
            }
        }

        foreach (var id in removed)
        {
            @event.RemoveTicketType(id);
        }

        return null;
    }

    public static Failure CapacityBelowTaken(int index, int taken) => Invalid(
        $"TicketTypes[{index}].Capacity",
        $"A capacidade não pode ficar abaixo dos {taken} ingressos já vendidos ou reservados.");

    private static Failure Invalid(string field, string message) => new(FailureKind.Validation, "InvalidEvent", message, field);
}

/// <summary>A capacity the database refused to set (fewer units than taken); thrown to roll the whole edit back.</summary>
internal sealed class CapacityTakenException : Exception
{
    public CapacityTakenException()
    {
    }

    public CapacityTakenException(string message)
        : base(message)
    {
    }

    public CapacityTakenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CapacityTakenException(int index, int taken)
        : base($"Ticket Type {index} cannot drop below the {taken} units taken.")
    {
        Index = index;
        Taken = taken;
    }

    /// <summary>Its position in the form.</summary>
    public int Index { get; }

    public int Taken { get; }
}

/// <summary>What an edit changed, for the audit trail: "Pista: preço R$ 180,00 → R$ 200,00; capacidade 100 → 120".</summary>
internal static class EventChanges
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public sealed record TicketTypeState(string Name, decimal Price, int Capacity);

    public sealed record State(
        string Name,
        string Description,
        EventCategory Category,
        EventVenue Venue,
        EventSchedule Schedule,
        int PurchaseLimit,
        IReadOnlyDictionary<Guid, TicketTypeState> TicketTypes);

    /// <summary>The Event as the form edits it, read now (the Capacity the form asked for, once applied).</summary>
    public static State Snapshot(Event @event) => new(
        @event.Name,
        @event.Description,
        @event.Category,
        @event.Venue,
        @event.Schedule,
        @event.PurchaseLimit,
        @event.TicketTypes.ToDictionary(t => t.Id, t => new TicketTypeState(t.Name, t.Price.Amount, t.Capacity)));

    /// <summary>Every change, separated by " | "; null when nothing changed. At most 500 characters.</summary>
    public static string? Describe(State before, State after)
    {
        var changes = new List<string>();

        var details = new List<string>();
        AddIf(details, before.Name != after.Name, "nome");
        AddIf(details, before.Description != after.Description, "descrição");
        AddIf(details, before.Category != after.Category, "categoria");
        AddIf(details, before.Venue != after.Venue, "local");
        AddIf(
            details,
            before.Schedule.StartsAt != after.Schedule.StartsAt
                || before.Schedule.EndsAt != after.Schedule.EndsAt
                || before.Schedule.TimeZoneId != after.Schedule.TimeZoneId,
            "data e horário");
        AddIf(
            details,
            before.Schedule.SalesStartAt != after.Schedule.SalesStartAt || before.Schedule.SalesEndAt != after.Schedule.SalesEndAt,
            "janela de vendas");
        AddIf(details, before.PurchaseLimit != after.PurchaseLimit, $"limite por pessoa {before.PurchaseLimit} → {after.PurchaseLimit}");
        if (details.Count > 0)
        {
            changes.Add($"Evento: {string.Join("; ", details)}");
        }

        foreach (var (id, was) in before.TicketTypes)
        {
            if (!after.TicketTypes.TryGetValue(id, out var now))
            {
                changes.Add($"{was.Name}: removido");
                continue;
            }

            var parts = new List<string>();
            AddIf(parts, was.Name != now.Name, $"nome “{was.Name}” → “{now.Name}”");
            AddIf(parts, was.Price != now.Price, $"preço {Brl(was.Price)} → {Brl(now.Price)}");
            AddIf(parts, was.Capacity != now.Capacity, $"capacidade {was.Capacity} → {now.Capacity}");
            if (parts.Count > 0)
            {
                changes.Add($"{was.Name}: {string.Join("; ", parts)}");
            }
        }

        changes.AddRange(after.TicketTypes
            .Where(t => !before.TicketTypes.ContainsKey(t.Key))
            .Select(t => $"{t.Value.Name}: adicionado ({Brl(t.Value.Price)}, capacidade {t.Value.Capacity})"));

        if (changes.Count == 0)
        {
            return null;
        }

        var text = string.Join(" | ", changes);
        if (text.Length <= 500)
        {
            return text;
        }

        // Cut before a character that is half of a pair, so the text stays valid.
        var cut = char.IsHighSurrogate(text[498]) ? 498 : 499;
        return text[..cut] + "…";
    }

    private static void AddIf(List<string> parts, bool changed, string part)
    {
        if (changed)
        {
            parts.Add(part);
        }
    }

    /// <summary>"R$ 180,00", with an ordinary space (the culture's own format has a no-break one).</summary>
    private static string Brl(decimal amount) => "R$ " + amount.ToString("N2", PtBr);
}
