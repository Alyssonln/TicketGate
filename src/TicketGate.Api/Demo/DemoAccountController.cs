using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Demo;

namespace TicketGate.Api.Demo;

/// <summary>The demo's one-click entries (DemoMode only). Each signs in, like logging in does.</summary>
[ApiController]
[Route("api/account/demo")]
[AllowAnonymous]
public sealed class DemoAccountController(
    ICommandHandler<StartDemoVisitorCommand, Result<Account>> startVisitor,
    ICommandHandler<SignInAsDemoAdministratorCommand, Result<Account>> signInAsAdministrator) : ControllerBase
{
    /// <summary>
    /// "Experimentar como Comprador": creates a Visitante of your own, already with Tickets, a Check-in, cancellations
    /// and e-mails, and signs it in. Deleted in the daily reset.
    /// </summary>
    /// <response code="404">This is not the demo.</response>
    /// <response code="429">Too many attempts from this address; try again in a minute.</response>
    [HttpPost("visitor", Name = "StartDemoVisitor")]
    [EnableRateLimiting(RateLimits.Account)]
    [ProducesResponseType<Account>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<Account>> StartVisitor(CancellationToken cancellationToken)
    {
        var visitor = await startVisitor.HandleAsync(new StartDemoVisitorCommand(), cancellationToken);
        return visitor.IsSuccess ? Created("/api/me", visitor.Value) : this.ToProblem(visitor.Failure!);
    }

    /// <summary>"Entrar como Administrador": signs in the demo's shared Administrator.</summary>
    /// <response code="404">This is not the demo (or it has no Administrator).</response>
    /// <response code="429">Too many attempts from this address; try again in a minute.</response>
    [HttpPost("admin", Name = "SignInAsDemoAdministrator")]
    [EnableRateLimiting(RateLimits.Account)]
    [ProducesResponseType<Account>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<Account>> SignInAsAdministrator(CancellationToken cancellationToken)
    {
        var administrator = await signInAsAdministrator.HandleAsync(new SignInAsDemoAdministratorCommand(), cancellationToken);
        return administrator.IsSuccess ? administrator.Value : this.ToProblem(administrator.Failure!);
    }
}
