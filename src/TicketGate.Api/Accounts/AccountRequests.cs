using System.ComponentModel.DataAnnotations;

namespace TicketGate.Api.Accounts;

/// <summary>Public sign-up of a Buyer.</summary>
public sealed record RegisterRequest(
    [property: Required, MaxLength(100)] string Name,
    [property: Required, EmailAddress, MaxLength(256)] string Email,
    [property: Required, MinLength(8), MaxLength(128)] string Password);

public sealed record LoginRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required] string Password);

/// <summary>The token the SPA sends back in the <c>X-XSRF-TOKEN</c> header on every mutation.</summary>
public sealed record AntiforgeryTokenResponse(string Token);
