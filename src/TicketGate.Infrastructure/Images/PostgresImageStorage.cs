using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Images;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Images;

/// <summary>A row of the Images table: the bytes of one uploaded image (bytea), never changed once written.</summary>
internal sealed class ImageRecord
{
    public Guid Id { get; init; }
    public required string ContentType { get; init; }
    public required byte[] Content { get; init; }

    /// <summary>A strong HTTP validator: the SHA-256 of the bytes, quoted.</summary>
    public required string ETag { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public static ImageRecord Create(string contentType, byte[] content, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        ContentType = contentType,
        Content = content,
        ETag = $"\"{Convert.ToHexStringLower(SHA256.HashData(content))}\"",
        CreatedAt = now,
    };
}

/// <summary>
/// Images kept in PostgreSQL (covers are few and at most 2 MB), behind <see cref="IImageStorage"/> so a blob
/// store can take over without touching the use cases.
/// </summary>
internal sealed class PostgresImageStorage(TicketGateDbContext db) : IImageStorage
{
    public Guid Add(string contentType, byte[] content, DateTimeOffset now)
    {
        var image = ImageRecord.Create(contentType, content, now);
        db.Images.Add(image);
        return image.Id;
    }

    public void Remove(Guid id) =>
        // Deleting by key needs no bytes: a stand-in with the id is enough.
        db.Images.Remove(new ImageRecord { Id = id, ContentType = "", Content = [], ETag = "" });

    public async Task<StoredImage?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Images
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new StoredImage(i.Id, i.ContentType, i.Content, i.ETag))
            .SingleOrDefaultAsync(cancellationToken);
}
