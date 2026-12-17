using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Payments;

namespace TicketGate.Api.Payments;

/// <summary>
/// Where the Pix provider tells the platform a Charge was paid. Not for the SPA: no session, no antiforgery token;
/// the provider's signature over the raw body vouches for it. A 200 tells the provider to stop retrying; a 5xx (any
/// failure) makes it retry, which is safe because a repeated Pix has no effect.
/// </summary>
[ApiController]
[Route("api/webhooks/pix")]
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class PixWebhookController(ICommandHandler<ReceivePixWebhookCommand, Result> receive) : ControllerBase
{
    private const string TimestampHeader = "X-Webhook-Timestamp";
    private const string SignatureHeader = "X-Webhook-Signature";

    [HttpPost]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        // The signature covers the exact bytes sent, so the body is read as it came, not model-bound.
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(cancellationToken);

        var received = await receive.HandleAsync(
            new ReceivePixWebhookCommand(
                body,
                Request.Headers[TimestampHeader].FirstOrDefault(),
                Request.Headers[SignatureHeader].FirstOrDefault()),
            cancellationToken);

        return received.IsSuccess ? Ok() : this.ToProblem(received.Failure!);
    }
}
