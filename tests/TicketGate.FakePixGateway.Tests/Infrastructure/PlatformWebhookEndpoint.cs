using System.Collections.Concurrent;
using System.Net;

namespace TicketGate.FakePixGateway.Tests.Infrastructure;

/// <summary>
/// Stands in for the platform's webhook endpoint: records every delivery the gateway makes and answers with the
/// statuses it was told to (200 once they run out).
/// </summary>
public sealed class PlatformWebhookEndpoint : HttpMessageHandler
{
    private readonly ConcurrentQueue<WebhookDelivery> _received = new();
    private readonly ConcurrentQueue<HttpStatusCode> _answers = new();

    public IReadOnlyList<WebhookDelivery> Received => [.. _received];

    /// <summary>The next deliveries are answered with these, in order.</summary>
    public void AnswerWith(params HttpStatusCode[] statuses)
    {
        foreach (var status in statuses)
        {
            _answers.Enqueue(status);
        }
    }

    public void Reset()
    {
        _received.Clear();
        _answers.Clear();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        _received.Enqueue(new WebhookDelivery(
            request.RequestUri!,
            body,
            request.Headers.TryGetValues("X-Webhook-Timestamp", out var timestamps) ? timestamps.Single() : null,
            request.Headers.TryGetValues("X-Webhook-Signature", out var signatures) ? signatures.Single() : null));

        return new HttpResponseMessage(_answers.TryDequeue(out var status) ? status : HttpStatusCode.OK);
    }
}

public sealed record WebhookDelivery(Uri Url, string Body, string? Timestamp, string? Signature);
