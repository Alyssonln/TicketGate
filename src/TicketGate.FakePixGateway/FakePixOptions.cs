using System.ComponentModel.DataAnnotations;

namespace TicketGate.FakePixGateway;

/// <summary>Settings under <c>FakePix</c>. Everything here is fictitious: no real bank, key or receiver.</summary>
internal sealed class FakePixOptions
{
    public const string Section = "FakePix";

    /// <summary>What the platform sends in the <c>X-Api-Key</c> header.</summary>
    [Required]
    public string ApiKey { get; set; } = "";

    /// <summary>The receiver's name in the BR Code and on the Fake Bank page.</summary>
    public string ReceiverName { get; set; } = "TICKETGATE DEMO";

    public string ReceiverCity { get; set; } = "SAO PAULO";

    /// <summary>A random-key (EVP) Pix key that belongs to nobody.</summary>
    public string PixKey { get; set; } = "7d9f0335-8dcc-4054-9bf9-0dbd61d36906";

    /// <summary>Host of the payload URLs the BR Codes point at; nothing answers there, so no real bank app can pay.</summary>
    public string LocationHost { get; set; } = "pix.ticketgate.invalid";

    /// <summary>How long a Devolução is processing (EM_PROCESSAMENTO) before it is given back (DEVOLVIDO).</summary>
    public TimeSpan RefundProcessingTime { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Where and how the platform is told about Pix received.</summary>
    public WebhookOptions Webhook { get; set; } = new();
}

/// <summary>Settings under <c>FakePix:Webhook</c>.</summary>
internal sealed class WebhookOptions
{
    /// <summary>The platform's webhook endpoint; without one, payments notify nobody.</summary>
    public Uri? Url { get; set; }

    /// <summary>The key both sides share to sign and check each delivery (HMAC-SHA256).</summary>
    public string Secret { get; set; } = "";

    /// <summary>How many times a delivery is tried before the gateway gives up on it.</summary>
    public int MaxAttempts { get; set; } = 6;

    /// <summary>The wait after the first failed attempt; each further one waits twice the previous.</summary>
    public TimeSpan FirstRetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How often the background worker looks for deliveries that are due.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);
}
