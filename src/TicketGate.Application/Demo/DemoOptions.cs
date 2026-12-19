namespace TicketGate.Application.Demo;

/// <summary>
/// Settings under <c>Demo</c>. <see cref="Enabled"/> is DemoMode: the one-click entries, the in-app inbox and, in the
/// SPA, the banner and the "Simular pagamento (demo)" button. Off unless configured (the AppHost turns it on).
/// </summary>
public sealed class DemoOptions
{
    public const string Section = "Demo";

    public bool Enabled { get; set; }

    /// <summary>Where the Buyer's browser reaches the Fake Bank (the Fake Pix Gateway), to pay a Charge in the demo.</summary>
    public Uri? FakeBankUrl { get; set; }

    /// <summary>The demo's Administrator, shared by every recruiter who enters as one (seeded, like any Administrator).</summary>
    public string AdminEmail { get; set; } = "admin@ticketgate.local";
}

/// <summary>What the SPA needs to know of the demo: whether it is one, and where the Fake Bank is.</summary>
public sealed record DemoSettings(bool Enabled, Uri? FakeBankUrl);
