using System.Security.Claims;
using TicketGate.Application.Abstractions;

namespace TicketGate.Api.Accounts;

/// <summary>The user of the current HTTP request, from Identity's session cookie.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public Guid? Id =>
        Guid.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public bool IsInRole(string role) => User?.IsInRole(role) ?? false;
}
