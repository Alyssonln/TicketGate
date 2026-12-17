using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TicketGate.Api.Http;

/// <summary>Rate limiting policies. <see cref="Account"/> slows down password guessing and sign-up abuse.</summary>
internal static class RateLimits
{
    public const string Account = "account";

    public static void Add(RateLimiterOptions options, IConfiguration configuration)
    {
        var permitLimit = configuration.GetValue("RateLimiting:Account:PermitLimit", 10);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        // Per client address: 10 sign-in or sign-up attempts a minute by default.
        options.AddPolicy(Account, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
    }
}
