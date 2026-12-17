using Microsoft.AspNetCore.Mvc;
using TicketGate.Application.Abstractions;

namespace TicketGate.Api.Http;

/// <summary>Turns a use case's expected failure into a ProblemDetails response (RFC 9457).</summary>
internal static class FailureResults
{
    public static ActionResult ToProblem(this ControllerBase controller, Failure failure)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(failure);

        if (failure.Kind == FailureKind.Validation && failure.Field is not null)
        {
            controller.ModelState.AddModelError(failure.Field, failure.Message);
            return controller.ValidationProblem(controller.ModelState);
        }

        var problem = controller.Problem(statusCode: StatusCode(failure.Kind), title: failure.Message);
        var details = (ProblemDetails)problem.Value!;
        details.Extensions["code"] = failure.Code;
        foreach (var (key, value) in failure.Data)
        {
            details.Extensions[key] = value;
        }

        return problem;
    }

    private static int StatusCode(FailureKind kind) => kind switch
    {
        FailureKind.Validation => StatusCodes.Status400BadRequest,
        FailureKind.Unauthorized => StatusCodes.Status401Unauthorized,
        FailureKind.NotFound => StatusCodes.Status404NotFound,
        FailureKind.Conflict => StatusCodes.Status409Conflict,
        FailureKind.Unprocessable => StatusCodes.Status422UnprocessableEntity,
        FailureKind.Locked => StatusCodes.Status423Locked,
        FailureKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
