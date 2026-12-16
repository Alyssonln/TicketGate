using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TicketGate.Api.Http;

/// <summary>
/// Responses are JSON (this is also what the OpenAPI document advertises), except problems,
/// which keep <c>application/problem+json</c> (RFC 9457). A plain <see cref="ProducesAttribute"/>
/// would force <c>application/json</c> on them too.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class ProducesJsonAttribute() : ProducesAttribute("application/json")
{
    public override void OnResultExecuting(ResultExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Result is ObjectResult { Value: ProblemDetails })
        {
            return;
        }

        base.OnResultExecuting(context);
    }
}
