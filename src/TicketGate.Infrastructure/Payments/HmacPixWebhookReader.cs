using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TicketGate.Application.Payments;

namespace TicketGate.Infrastructure.Payments;

/// <summary>
/// Adapter: the Fake Pix Gateway's webhook. BACEN's body (<c>{"pix":[{endToEndId, txid, valor, horario}]}</c>; a
/// Pix that also lists <c>devolucoes</c> reports those instead),
/// signed with HMAC-SHA256 under the shared secret: <c>X-Webhook-Signature: sha256=</c> + hex of the MAC of
/// <c>{X-Webhook-Timestamp}.{body}</c>. A timestamp more than <see cref="Tolerance"/> away from now is a replay.
/// </summary>
internal sealed class HmacPixWebhookReader(IOptions<PixGatewayOptions> options, TimeProvider clock) : IPixWebhookReader
{
    public const string TimestampHeader = "X-Webhook-Timestamp";
    public const string SignatureHeader = "X-Webhook-Signature";

    private const string SignaturePrefix = "sha256=";

    /// <summary>How far the provider's clock and ours may disagree, and how late a delivery may arrive.</summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public PixWebhookReading Read(string body, string? timestamp, string? signature)
    {
        ArgumentNullException.ThrowIfNull(body);

        var secret = options.Value.WebhookSecret;
        if (secret.Length == 0
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || signature is null
            || !signature.StartsWith(SignaturePrefix, StringComparison.Ordinal))
        {
            return new PixWebhookReading.Rejected();
        }

        var expected = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))));
        var sent = Encoding.ASCII.GetBytes(signature[SignaturePrefix.Length..].ToLowerInvariant());
        if (!CryptographicOperations.FixedTimeEquals(expected, sent))
        {
            return new PixWebhookReading.Rejected();
        }

        var signedAt = seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : DateTimeOffset.MaxValue;
        if ((clock.GetUtcNow() - signedAt).Duration() > Tolerance)
        {
            return new PixWebhookReading.Rejected();
        }

        return Parse(body);
    }

    private static PixWebhookReading Parse(string body)
    {
        WebhookJson? webhook;
        try
        {
            webhook = JsonSerializer.Deserialize<WebhookJson>(body, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return new PixWebhookReading.Malformed();
        }

        var payments = new List<PixPayment>();
        var refunds = new List<PixRefundNotice>();
        foreach (var pix in webhook?.Pix ?? [])
        {
            if (pix is not { EndToEndId: { Length: > 0 } endToEndId, Txid: { Length: > 0 } txid, Horario: { } paidAt }
                || !decimal.TryParse(pix.Valor, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            {
                return new PixWebhookReading.Malformed();
            }

            if (pix.Devolucoes is not { Count: > 0 } devolucoes)
            {
                payments.Add(new PixPayment(endToEndId, txid, amount, paidAt.ToUniversalTime()));
                continue;
            }

            // A Pix with Devoluções is BACEN telling how they went, not the Pix arriving again.
            foreach (var refund in devolucoes)
            {
                if (refund is not { Id: { Length: > 0 } refundId, Status: { Length: > 0 } status })
                {
                    return new PixWebhookReading.Malformed();
                }

                if (status != BacenRefundJson.Done)
                {
                    continue;
                }

                if (refund.Horario?.Liquidacao is not { } completedAt)
                {
                    return new PixWebhookReading.Malformed();
                }

                refunds.Add(new PixRefundNotice(endToEndId, refundId, completedAt.ToUniversalTime()));
            }
        }

        return webhook?.Pix is null ? new PixWebhookReading.Malformed() : new PixWebhookReading.Payments(payments, refunds);
    }

    private sealed record WebhookJson(IReadOnlyList<PixJson?>? Pix);

    private sealed record PixJson(
        string? EndToEndId, string? Txid, string? Valor, DateTimeOffset? Horario, IReadOnlyList<BacenRefundJson?>? Devolucoes);
}
