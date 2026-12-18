using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Persistence;

namespace TicketGate.FakePixGateway.Webhooks;

/// <summary>
/// Tells the platform about Pix received, as BACEN's webhook does (<c>{"pix":[...]}</c>). Each delivery is signed:
/// <c>X-Webhook-Timestamp</c> holds Unix seconds and <c>X-Webhook-Signature</c> is
/// <c>sha256=</c> + hex HMAC-SHA256 of <c>{timestamp}.{body}</c>, so a capture cannot be replayed later.
/// </summary>
internal sealed partial class WebhookDispatcher(
    FakePixDbContext db,
    IHttpClientFactory httpClients,
    IOptions<FakePixOptions> options,
    TimeProvider clock,
    ILogger<WebhookDispatcher> logger)
{
    public const string HttpClientName = "webhooks";
    public const string TimestampHeader = "X-Webhook-Timestamp";
    public const string SignatureHeader = "X-Webhook-Signature";

    private WebhookOptions Settings => options.Value.Webhook;

    /// <summary>Queues the webhook of a Pix received; saved with whatever else the caller saves.</summary>
    public void Enqueue(PixJson pix) => Enqueue(pix, clock.GetUtcNow());

    /// <summary>
    /// Queues a webhook about <paramref name="pix"/> (a Pix, or a Pix with its concluded Devoluções), first sent at
    /// <paramref name="dueAt"/>; saved with whatever else the caller saves.
    /// </summary>
    public void Enqueue(object pix, DateTimeOffset dueAt)
    {
        if (Settings.Url is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        db.Webhooks.Add(new OutgoingWebhook
        {
            Body = JsonSerializer.Serialize(new { pix = new[] { pix } }, JsonSerializerOptions.Web),
            CreatedAt = now,
            NextAttemptAt = dueAt,
        });
    }

    /// <summary>Tries every delivery that is due; a failure waits twice as long as the previous one.</summary>
    public async Task DeliverDueAsync(CancellationToken cancellationToken)
    {
        if (Settings.Url is not { } url)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var due = await db.Webhooks
            .Where(w => w.DeliveredAt == null && w.GaveUpAt == null && w.NextAttemptAt <= now)
            .OrderBy(w => w.Id)
            .ToListAsync(cancellationToken);

        foreach (var webhook in due)
        {
            webhook.Attempts++;
            // Each attempt is signed when it is sent: a slow batch must not send stale timestamps.
            if (await SendAsync(url, webhook.Body, clock.GetUtcNow(), cancellationToken))
            {
                webhook.DeliveredAt = now;
            }
            else if (webhook.Attempts >= Settings.MaxAttempts)
            {
                webhook.GaveUpAt = now;
                LogGaveUp(logger, webhook.Id, webhook.Attempts);
            }
            else
            {
                webhook.NextAttemptAt = now + Settings.FirstRetryAfter * Math.Pow(2, webhook.Attempts - 1);
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<bool> SendAsync(Uri url, string body, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(TimestampHeader, timestamp);
        request.Headers.Add(SignatureHeader, Sign(timestamp, body));

        try
        {
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException exception)
        {
            LogUnreachable(logger, exception);
            return false;
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(logger, exception);
            return false;
        }
    }

    private string Sign(string timestamp, string body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(Settings.Secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The platform's webhook endpoint could not be reached")]
    private static partial void LogUnreachable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Gave up on webhook {WebhookId} after {Attempts} attempts")]
    private static partial void LogGaveUp(ILogger logger, long webhookId, int attempts);
}
