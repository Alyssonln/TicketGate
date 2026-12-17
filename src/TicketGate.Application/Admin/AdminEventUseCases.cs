using TicketGate.Application.Abstractions;
using TicketGate.Application.Auditing;
using TicketGate.Application.Catalog;
using TicketGate.Application.Images;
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

/// <summary>Replaces an Event's details and Ticket Types with what the form holds.</summary>
public sealed class EditEventDetailsHandler(
    IEventRepository events, IAuditLog audit, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<EditEventDetailsCommand, Result>
{
    public async Task<Result> HandleAsync(EditEventDetailsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var @event = await events.FindAsync(command.Id, cancellationToken);
        if (@event is null)
        {
            return Result.Fail(AdminFailures.EventNotFound);
        }

        var form = command.Form;
        var valid = ValidEventForm.From(form);
        if (!valid.IsSuccess)
        {
            return Result.Fail(valid.Failure!);
        }

        var now = clock.GetUtcNow();
        @event.UpdateDetails(form.Name, form.Description, form.Category, valid.Value.Venue, valid.Value.Schedule, form.PurchaseLimit);
        if (TicketTypeChanges.Apply(@event, form.TicketTypes, now) is { } invalid)
        {
            return Result.Fail(invalid);
        }

        audit.Record(AuditTrail.Entry(currentUser, now, AuditActions.EventUpdated, @event.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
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
}

internal static class AuditTrail
{
    public static AuditEntry Entry(ICurrentUser currentUser, DateTimeOffset now, string action, Guid subjectId) =>
        new(
            Guid.CreateVersion7(now),
            now,
            currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Administrator changes Events."),
            action,
            subjectId);
}

/// <summary>
/// Makes an Event's Ticket Types match the form: listed ones are updated, new ones (no id) added, the rest removed.
/// </summary>
internal static class TicketTypeChanges
{
    public static Failure? Apply(Event @event, IReadOnlyList<TicketTypeForm> wanted, DateTimeOffset now)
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

            if (wanted[i].Capacity < ticketType.Capacity - ticketType.Available)
            {
                return Invalid(
                    $"TicketTypes[{i}].Capacity",
                    $"A capacidade não pode ficar abaixo dos {ticketType.Capacity - ticketType.Available} ingressos já vendidos ou reservados.");
            }
        }

        if (@event.Status == EventStatus.Published && wanted.Count == 0)
        {
            return Invalid("TicketTypes", "Um evento publicado precisa de ao menos um tipo de ingresso.");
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

        foreach (var removed in existing.Keys.Except(seen))
        {
            @event.RemoveTicketType(removed);
        }

        return null;
    }

    private static Failure Invalid(string field, string message) => new(FailureKind.Validation, "InvalidEvent", message, field);
}
