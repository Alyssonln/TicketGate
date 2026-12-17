using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using TicketGate.Application.Tickets;

namespace TicketGate.Infrastructure.Tickets;

/// <summary>Settings under <c>Tickets</c>.</summary>
public sealed class TicketOptions
{
    public const string Section = "Tickets";

    /// <summary>
    /// The key the QR tokens are derived from. It lives outside the database (a secret), so a leaked database holds
    /// only hashes; changing it changes every QR, so it must stay the same.
    /// </summary>
    public string TokenKey { get; set; } = "";
}

/// <summary>
/// A Ticket's token: HMAC-SHA256(key, "{ticket id}:{QR version}") truncated to 128 bits (RFC 2104 §5 allows it),
/// in base64url: 22 characters, unpredictable without the key, and the same every time it is shown.
/// </summary>
internal sealed class HmacTicketTokens(IOptions<TicketOptions> options) : ITicketTokens
{
    public string TokenFor(Guid ticketId, int qrVersion)
    {
        var key = options.Value.TokenKey;
        if (key.Length == 0)
        {
            throw new InvalidOperationException("Tickets:TokenKey is not set: Tickets cannot get their QR tokens.");
        }

        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes($"{ticketId:N}:{qrVersion}"));
        return Convert.ToBase64String(mac, 0, 16).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
