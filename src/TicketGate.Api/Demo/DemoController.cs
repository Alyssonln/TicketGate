using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Demo;

namespace TicketGate.Api.Demo;

/// <summary>What the SPA needs for the demo, and the demo's in-app inbox.</summary>
[ApiController]
[Route("api/demo")]
public sealed class DemoController(
    IQueryHandler<GetDemoSettingsQuery, DemoSettings> getSettings,
    IQueryHandler<ListDemoInboxQuery, Result<DemoEmail[]>> listInbox) : ControllerBase
{
    /// <summary>Whether this is the demo (DemoMode), and where the Fake Bank pays a Charge.</summary>
    [HttpGet(Name = "GetDemoSettings")]
    [AllowAnonymous]
    [ProducesResponseType<DemoSettings>(StatusCodes.Status200OK)]
    public Task<DemoSettings> GetSettings(CancellationToken cancellationToken) =>
        getSettings.HandleAsync(new GetDemoSettingsQuery(), cancellationToken);

    /// <summary>
    /// "E-mails recebidos (demo)": the e-mails queued for the signed-in Buyer, newest first, as rendered (the demo
    /// sends none).
    /// </summary>
    /// <response code="401">Nobody is signed in.</response>
    /// <response code="404">This is not the demo.</response>
    [HttpGet("emails", Name = "ListDemoInbox")]
    [Authorize]
    [ProducesResponseType<IReadOnlyList<DemoEmail>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<DemoEmail>>> ListInbox(CancellationToken cancellationToken)
    {
        var inbox = await listInbox.HandleAsync(new ListDemoInboxQuery(), cancellationToken);
        return inbox.IsSuccess ? inbox.Value! : this.ToProblem(inbox.Failure!);
    }
}
