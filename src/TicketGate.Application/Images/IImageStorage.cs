namespace TicketGate.Application.Images;

/// <summary>An image as stored: its bytes, the type they were recognised as, and a validator for HTTP caches.</summary>
public sealed record StoredImage(Guid Id, string ContentType, byte[] Content, string ETag);

/// <summary>
/// Port: where uploaded images (Event covers) are kept. An image never changes once stored; replacing one
/// stores a new image with a new id. Adding and removing join the request's <see cref="Abstractions.IUnitOfWork"/>.
/// </summary>
public interface IImageStorage
{
    /// <summary>Stores the image when the unit of work is saved, and returns the id it will have.</summary>
    Guid Add(string contentType, byte[] content, DateTimeOffset now);

    /// <summary>Removes the image when the unit of work is saved.</summary>
    void Remove(Guid id);

    Task<StoredImage?> FindAsync(Guid id, CancellationToken cancellationToken);
}
