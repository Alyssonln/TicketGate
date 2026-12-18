namespace TicketGate.Application.Auditing;

/// <summary>
/// One Administrator action: who did it (<see cref="ActorId"/>), when, what (<see cref="Action"/>) and to what
/// (<see cref="SubjectId"/>, e.g. an Event's id), with <see cref="Detail"/> when the action has one (e.g. why a Ticket
/// was cancelled).
/// </summary>
public sealed record AuditEntry(
    Guid Id, DateTimeOffset At, Guid ActorId, string Action, Guid SubjectId, string? Detail = null);

/// <summary>The actions recorded so far; their names are part of the API (the panel shows them).</summary>
public static class AuditActions
{
    public const string EventCreated = nameof(EventCreated);
    public const string EventUpdated = nameof(EventUpdated);
    public const string EventCoverChanged = nameof(EventCoverChanged);
    public const string EventPublished = nameof(EventPublished);
    public const string EventUnpublished = nameof(EventUnpublished);
    public const string CancellationApproved = nameof(CancellationApproved);
    public const string CancellationRefused = nameof(CancellationRefused);
    public const string TicketCancelled = nameof(TicketCancelled);
    public const string TicketCheckedIn = nameof(TicketCheckedIn);
}

/// <summary>Port: the audit trail. Entries are written with the change they describe (same unit of work).</summary>
public interface IAuditLog
{
    void Record(AuditEntry entry);

    /// <summary>Everything done to one subject, oldest first.</summary>
    Task<IReadOnlyList<AuditEntry>> ListForAsync(Guid subjectId, CancellationToken cancellationToken);

    /// <summary>Everything done to any of these subjects (e.g. an Order and its Tickets), oldest first.</summary>
    Task<IReadOnlyList<AuditEntry>> ListForAsync(IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken);
}
