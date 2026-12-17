using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Images;

public sealed record GetImageQuery(Guid Id);

/// <summary>A stored image (an Event cover), for anyone: covers are shown in the public catalog.</summary>
public sealed class GetImageHandler(IImageStorage images) : IQueryHandler<GetImageQuery, StoredImage?>
{
    public Task<StoredImage?> HandleAsync(GetImageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return images.FindAsync(query.Id, cancellationToken);
    }
}
