using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TicketGate.Api.Http;

/// <summary>
/// Every POST, PUT, PATCH and DELETE must carry the antiforgery token in the <c>X-XSRF-TOKEN</c> header
/// (together with its cookie); otherwise the request is refused with a 400 before the action runs.
/// MVC's own AutoValidateAntiforgeryToken filter needs the Razor view services, which an API does not register.
/// </summary>
internal sealed class ValidateAntiforgeryOnMutations(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Endpoints called by other servers (the Pix provider's webhook) prove themselves another way.
        if (context.ActionDescriptor.EndpointMetadata.OfType<IgnoreAntiforgeryTokenAttribute>().Any())
        {
            return;
        }

        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
        {
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Token antiforgery ausente ou inválido.",
                Detail = "Obtenha um token em /api/antiforgery/token e envie-o no cabeçalho X-XSRF-TOKEN.",
            })
            { StatusCode = StatusCodes.Status400BadRequest };
        }
    }
}
