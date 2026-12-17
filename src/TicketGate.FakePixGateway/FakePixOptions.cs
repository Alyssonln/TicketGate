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
}
