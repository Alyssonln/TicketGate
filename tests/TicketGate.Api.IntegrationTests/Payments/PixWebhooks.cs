using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Payments;

/// <summary>
/// Plays the Pix provider's side of the webhook: <c>POST /api/webhooks/pix</c> with BACEN's body, signed the way the
/// Fake Pix Gateway signs it (its contract tests check the gateway against the platform's reader).
/// </summary>
internal sealed class PixWebhooks(TicketGateApiFactory api)
{
    /// <summary>A Pix as BACEN's webhook lists it.</summary>
    public static PixBody PixFor(OrderBody order, DateTimeOffset paidAt, string? endToEndId = null) =>
        new(
            endToEndId ?? NewEndToEndId(),
            order.Id.ToString("N"),
            order.Total.ToString("0.00", CultureInfo.InvariantCulture),
            paidAt);

    public static string NewEndToEndId() => "E99999999202612161200" + RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ0123456789", 11);

    /// <summary>The order's Pix, paid now, notified and taken by the platform.</summary>
    public async Task<PixBody> PayAsync(OrderBody order)
    {
        var pix = PixFor(order, api.Clock.GetUtcNow());
        (await NotifyAsync(pix)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return pix;
    }

    /// <summary>The provider says a Devolução of <paramref name="pix"/> was concluded (BACEN: inside the Pix, under <c>devolucoes</c>).</summary>
    public Task<HttpResponseMessage> NotifyRefundAsync(PixBody pix, string refundId, decimal amount, DateTimeOffset completedAt) =>
        SendAsync(JsonSerializer.Serialize(
            new
            {
                pix = new[]
                {
                    new
                    {
                        pix.EndToEndId,
                        pix.Txid,
                        pix.Valor,
                        pix.Horario,
                        devolucoes = new[]
                        {
                            new
                            {
                                id = refundId,
                                rtrId = "D88888888202612161200ABCDEFGHIJK",
                                valor = amount.ToString("0.00", CultureInfo.InvariantCulture),
                                horario = new { solicitacao = completedAt.AddSeconds(-5), liquidacao = completedAt },
                                status = "DEVOLVIDO",
                            },
                        },
                    },
                },
            },
            JsonSerializerOptions.Web));

    public Task<HttpResponseMessage> NotifyAsync(PixBody pix, DateTimeOffset? signedAt = null, string? secret = null) =>
        SendAsync(JsonSerializer.Serialize(new { pix = new[] { pix } }, JsonSerializerOptions.Web), signedAt, secret);

    public async Task<HttpResponseMessage> SendAsync(string body, DateTimeOffset? signedAt = null, string? secret = null)
    {
        var timestamp = (signedAt ?? api.Clock.GetUtcNow()).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret ?? TicketGateApiFactory.PixWebhookSecret),
            Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/webhooks/pix", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Webhook-Timestamp", timestamp);
        request.Headers.Add("X-Webhook-Signature", "sha256=" + signature);

        // The provider has no session and no antiforgery token: the signature is what vouches for it.
        return await api.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
    }
}

public sealed record PixBody(string EndToEndId, string Txid, string Valor, DateTimeOffset Horario);
