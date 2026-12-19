using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Emails;

/// <summary>Settings under <c>Emails</c>.</summary>
public sealed class EmailOptions
{
    public const string Section = "Emails";

    /// <summary>Where the SPA is, for the links in the e-mails ("Meus ingressos", the checkout).</summary>
    public Uri AppUrl { get; set; } = new("http://localhost:5173/");

    /// <summary>The From header.</summary>
    public string From { get; set; } = "TicketGate <nao-responda@ticketgate.local>";

    /// <summary>
    /// The delivery of the outbox inside the API. Off by default: the public demo sends nothing (its inbox page reads
    /// the outbox); on in development, where Mailpit catches what is sent.
    /// </summary>
    public SweepOptions Delivery { get; set; } = new() { Interval = TimeSpan.FromSeconds(5) };

    /// <summary>Deliveries tried before a message is given up.</summary>
    public int MaxAttempts { get; set; } = 8;

    /// <summary>The wait after the first failure; it doubles after each one.</summary>
    public TimeSpan FirstRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public Uri MyTicketsUrl => new(Root, "meus-ingressos");

    public Uri OrderUrl(Guid orderId) => new(Root, $"pedidos/{orderId}");

    public Uri EventUrl(Guid eventId) => new(Root, $"eventos/{eventId}");

    /// <summary><see cref="AppUrl"/> ending in a slash, so relative links go under it rather than beside it.</summary>
    private Uri Root => AppUrl.AbsoluteUri.EndsWith('/') ? AppUrl : new Uri(AppUrl.AbsoluteUri + "/");
}
