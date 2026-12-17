using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Images;

namespace TicketGate.Api.Images;

/// <summary>Stored images (Event covers), public like the catalog that shows them.</summary>
[ApiController]
[Route("api/images")]
public sealed class ImagesController(IQueryHandler<GetImageQuery, StoredImage?> getImage) : ControllerBase
{
    /// <summary>
    /// An image never changes once stored (a new cover gets a new id), so it is cached for a year; the ETag lets
    /// a cache revalidate it with <c>If-None-Match</c> (304).
    /// </summary>
    /// <response code="404">There is no image with this id.</response>
    [HttpGet("{id:guid}", Name = "GetImage")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, ImageFormats.Jpeg, ImageFormats.Png, ImageFormats.WebP)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var image = await getImage.HandleAsync(new GetImageQuery(id), cancellationToken);
        if (image is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Imagem não encontrada.");
        }

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        // FileContentResult answers If-None-Match with a 304 on its own.
        return File(image.Content, image.ContentType, lastModified: null, new EntityTagHeaderValue(image.ETag));
    }
}
