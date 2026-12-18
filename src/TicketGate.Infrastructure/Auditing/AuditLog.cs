using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Auditing;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Auditing;

/// <summary>The audit trail as a plain table, written in the same transaction as the change it records.</summary>
internal sealed class AuditLog(TicketGateDbContext db) : IAuditLog
{
    public void Record(AuditEntry entry) => db.AuditEntries.Add(entry);

    public async Task<IReadOnlyList<AuditEntry>> ListForAsync(Guid subjectId, CancellationToken cancellationToken) =>
        await db.AuditEntries
            .AsNoTracking()
            .Where(e => e.SubjectId == subjectId)
            .OrderBy(e => e.At)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditEntry>> ListForAsync(
        IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken)
    {
        var ids = subjectIds.ToList();
        return await db.AuditEntries
            .AsNoTracking()
            .Where(e => ids.Contains(e.SubjectId))
            .OrderBy(e => e.At)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);
    }
}
