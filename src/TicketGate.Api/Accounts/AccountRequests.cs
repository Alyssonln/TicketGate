using System.ComponentModel.DataAnnotations;

namespace TicketGate.Api.Accounts;

// Requests are records with properties, not positional records: MVC validation reads a positional record's
// attributes from its constructor parameters, while the OpenAPI generator reads them from its properties.

/// <summary>Public sign-up of a Buyer.</summary>
public sealed record RegisterRequest
{
    [Required, MaxLength(100)]
    public required string Name { get; init; }

    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MinLength(8), MaxLength(128)]
    public required string Password { get; init; }
}

public sealed record LoginRequest
{
    [Required, EmailAddress]
    public required string Email { get; init; }

    [Required]
    public required string Password { get; init; }
}

/// <summary>The token the SPA sends back in the <c>X-XSRF-TOKEN</c> header on every mutation.</summary>
public sealed record AntiforgeryTokenResponse(string Token);
