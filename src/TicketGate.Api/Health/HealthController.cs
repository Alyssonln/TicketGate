using Microsoft.AspNetCore.Mvc;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Health;

namespace TicketGate.Api.Health;

[ApiController]
[Route("api/health")]
public sealed class HealthController(IQueryHandler<GetSystemHealthQuery, SystemHealth> getSystemHealth)
    : ControllerBase
{
    /// <summary>Reports whether the platform and its database are up.</summary>
    /// <response code="200">Every component is healthy.</response>
    /// <response code="503">At least one component is unhealthy; the body says which.</response>
    [HttpGet(Name = "GetHealth")]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HealthResponse>> Get(CancellationToken cancellationToken)
    {
        var health = await getSystemHealth.HandleAsync(new GetSystemHealthQuery(), cancellationToken);

        var response = new HealthResponse(health.Status, health.Database, health.CheckedAt);
        return health.Status == ComponentStatus.Healthy
            ? Ok(response)
            : StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }
}

public sealed record HealthResponse(ComponentStatus Status, ComponentStatus Database, DateTimeOffset CheckedAt);
