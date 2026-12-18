using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Admin;
using TicketGate.Application.Images;

namespace TicketGate.Api.Admin;

/// <summary>The Administrator's Events, drafts included: create, edit, cover, publish. Every change is audited.</summary>
[ApiController]
[Route("api/admin/events")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminEventsController(
    IQueryHandler<ListAllEventsQuery, IReadOnlyList<AdminEventListItem>> listAllEvents,
    IQueryHandler<GetAdminEventDetailsQuery, AdminEventDetails?> getEvent,
    IQueryHandler<GetEventHistoryQuery, IReadOnlyList<AuditEntryView>?> getHistory,
    IQueryHandler<GetEventSalesQuery, EventSales?> getSales,
    ICommandHandler<CreateEventDraftCommand, Result<Guid>> createEvent,
    ICommandHandler<EditEventDetailsCommand, Result> editEvent,
    ICommandHandler<SetEventCoverCommand, Result> setCover,
    ICommandHandler<PublishEventDraftCommand, Result> publishEvent,
    ICommandHandler<UnpublishEventToDraftCommand, Result> unpublishEvent) : ControllerBase
{
    /// <summary>A little over the 2 MB a cover may have, for the multipart envelope.</summary>
    private const long MaxCoverRequestBytes = ImageFormats.MaxCoverBytes + (64 * 1024);

    /// <summary>Every Event, latest start first.</summary>
    [HttpGet(Name = "ListAdminEvents")]
    [ProducesResponseType<IReadOnlyList<AdminEventListItem>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<AdminEventListItem>> List(CancellationToken cancellationToken) =>
        await listAllEvents.HandleAsync(new ListAllEventsQuery(), cancellationToken);

    /// <summary>Creates a draft Event with its Ticket Types. It is not shown to Buyers until published.</summary>
    [HttpPost(Name = "CreateAdminEvent")]
    [ProducesResponseType<CreatedEventResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<CreatedEventResponse>> Create(
        EventFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var created = await createEvent.HandleAsync(new CreateEventDraftCommand(request.ToForm()), cancellationToken);
        return created.IsSuccess
            ? CreatedAtRoute("GetAdminEvent", new { id = created.Value }, new CreatedEventResponse(created.Value))
            : this.ToProblem(created.Failure!);
    }

    /// <summary>An Event as its form edits it, with what it still lacks to be published.</summary>
    /// <response code="404">There is no Event with this id.</response>
    [HttpGet("{id:guid}", Name = "GetAdminEvent")]
    [ProducesResponseType<AdminEventDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AdminEventDetails>> Get(Guid id, CancellationToken cancellationToken)
    {
        var details = await getEvent.HandleAsync(new GetAdminEventDetailsQuery(id), cancellationToken);
        return details is null ? EventNotFound() : details;
    }

    /// <summary>
    /// Replaces the Event's details and Ticket Types with the form's: listed Ticket Types are updated, new ones
    /// (no id) added, missing ones removed. With sales under way, what Buyers bought holds: a new price is for new
    /// Orders only, and a capacity moves without dropping below what is sold or reserved.
    /// </summary>
    /// <response code="400">The form breaks a rule, the capacity below what is taken included: the field at fault is named.</response>
    /// <response code="404">There is no Event with this id.</response>
    /// <response code="409">
    /// An Order was paid, so date, time, time zone and venue stay (EventScheduleLocked); or a Ticket Type with Orders
    /// would be removed (TicketTypeHasOrders).
    /// </response>
    [HttpPut("{id:guid}", Name = "UpdateAdminEvent")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Update(Guid id, EventFormRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var edited = await editEvent.HandleAsync(new EditEventDetailsCommand(id, request.ToForm()), cancellationToken);
        return edited.IsSuccess ? NoContent() : this.ToProblem(edited.Failure!);
    }

    /// <summary>Uploads the cover: a JPEG, PNG or WebP of up to 2 MB, in the <c>file</c> field. It replaces the previous one.</summary>
    /// <response code="400">The file is missing, too large, or not a JPEG, PNG or WebP.</response>
    /// <response code="404">There is no Event with this id.</response>
    [HttpPut("{id:guid}/cover", Name = "UploadAdminEventCover")]
    [RequestSizeLimit(MaxCoverRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxCoverRequestBytes)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> UploadCover(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length > ImageFormats.MaxCoverBytes)
        {
            // Not even read: the use case would refuse it anyway.
            ModelState.AddModelError("File", "A imagem de capa pode ter no máximo 2 MB.");
            return ValidationProblem(ModelState);
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);

        var uploaded = await setCover.HandleAsync(new SetEventCoverCommand(id, content.ToArray()), cancellationToken);
        return uploaded.IsSuccess ? NoContent() : this.ToProblem(uploaded.Failure!);
    }

    /// <summary>
    /// Publishes the Event: it appears in the catalog. Needs at least one Ticket Type and a cover; publishing an
    /// Event that is already published changes nothing.
    /// </summary>
    /// <response code="404">There is no Event with this id.</response>
    /// <response code="422">The Event still lacks something; the title says what.</response>
    [HttpPost("{id:guid}/publish", Name = "PublishAdminEvent")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Publish(Guid id, CancellationToken cancellationToken)
    {
        var published = await publishEvent.HandleAsync(new PublishEventDraftCommand(id), cancellationToken);
        return published.IsSuccess ? NoContent() : this.ToProblem(published.Failure!);
    }

    /// <summary>
    /// Takes the Event off the catalog (a draft again), only while nobody has ordered from it. A draft stays as it is.
    /// </summary>
    /// <response code="404">There is no Event with this id.</response>
    /// <response code="409">Someone has ordered from it (EventHasOrders), whatever became of the Order.</response>
    [HttpPost("{id:guid}/unpublish", Name = "UnpublishAdminEvent")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Unpublish(Guid id, CancellationToken cancellationToken)
    {
        var unpublished = await unpublishEvent.HandleAsync(new UnpublishEventToDraftCommand(id), cancellationToken);
        return unpublished.IsSuccess ? NoContent() : this.ToProblem(unpublished.Failure!);
    }

    /// <summary>The audit trail of the Event: who did what, and when, oldest first.</summary>
    /// <response code="404">There is no Event with this id.</response>
    [HttpGet("{id:guid}/history", Name = "GetAdminEventHistory")]
    [ProducesResponseType<IReadOnlyList<AuditEntryView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AuditEntryView>>> History(Guid id, CancellationToken cancellationToken)
    {
        var history = await getHistory.HandleAsync(new GetEventHistoryQuery(id), cancellationToken);
        return history is null ? EventNotFound() : Ok(history);
    }

    /// <summary>
    /// The Event's dashboard: sold, reserved now and available, per Ticket Type and in total, the revenue, and the
    /// Tickets paid each day at the venue.
    /// </summary>
    /// <response code="404">There is no Event with this id.</response>
    [HttpGet("{id:guid}/sales", Name = "GetAdminEventSales")]
    [ProducesResponseType<EventSales>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<EventSales>> Sales(Guid id, CancellationToken cancellationToken)
    {
        var sales = await getSales.HandleAsync(new GetEventSalesQuery(id), cancellationToken);
        return sales is null ? EventNotFound() : sales;
    }

    private ObjectResult EventNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Evento não encontrado.");
}
