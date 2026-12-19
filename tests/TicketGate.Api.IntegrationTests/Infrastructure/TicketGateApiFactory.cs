using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.Options;
using TicketGate.Application.Demo;
using TicketGate.Application.Emails;
using TicketGate.Application.Payments;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API in memory against the given PostgreSQL connection string.
/// The clock is replaced by a <see cref="FakeTimeProvider"/> the tests control.
/// Clients talk HTTPS, so the Secure session and antiforgery cookies travel as in a browser.
/// </summary>
public class TicketGateApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset InitialTime = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Where the demo says the Fake Bank is.</summary>
    public const string FakeBankUrl = "https://banco-simulado.test/";

    /// <summary>The key the Pix provider signs its webhooks with.</summary>
    public const string PixWebhookSecret = "segredo-do-webhook-de-teste";

    private readonly string _connectionString;
    private readonly IReadOnlyDictionary<string, string?> _settings;

    public TicketGateApiFactory(string connectionString, IReadOnlyDictionary<string, string?>? settings = null)
    {
        _connectionString = connectionString;
        _settings = settings ?? new Dictionary<string, string?>();
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    /// <summary>The API's clock for the current test; <see cref="ResetClock"/> gives the next test a fresh one.</summary>
    public FakeTimeProvider Clock { get; private set; } = new(InitialTime);

    /// <summary>
    /// Puts the clock back to <see cref="InitialTime"/>. A FakeTimeProvider never goes back in time, so a test
    /// that advanced it gets a new one; the API keeps seeing whichever is current.
    /// </summary>
    public void ResetClock() => Clock = new FakeTimeProvider(InitialTime);

    /// <summary>The Pix provider the API talks to: a double the tests inspect and control.</summary>
    public PixGatewayDouble PixGateway { get; } = new();

    /// <summary>The mail server the outbox is delivered to: a double the tests inspect and control.</summary>
    public EmailSenderDouble EmailSender { get; } = new();

    /// <summary>DemoMode, as the API reads it now: off unless a test turns it on.</summary>
    public bool DemoMode { get; set; }

    /// <summary>While true, every e-mail template fails to render.</summary>
    public bool EmailTemplatesFail { get; set; }

    /// <summary>Optional directory served as the API's web root (where the built SPA lives in production).</summary>
    public string? WebRoot { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:ticketgate", _connectionString);
        builder.UseSetting("PixGateway:WebhookSecret", PixWebhookSecret);
        builder.UseSetting("Tickets:TokenKey", "chave-dos-tokens-de-ingresso-de-teste");
        // Tests run the sweep themselves, when the clock says so.
        builder.UseSetting("Orders:ExpirySweep:Enabled", "false");
        builder.UseSetting("Refunds:Sweep:Enabled", "false");
        builder.UseSetting("Cancellations:Sweep:Enabled", "false");
        builder.UseSetting("Emails:Delivery:Enabled", "false");
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        if (WebRoot is not null)
        {
            builder.UseWebRoot(WebRoot);
        }

        builder.ConfigureTestServices(services =>
        {
            var clock = new CurrentClock(this);
            services.AddSingleton<TimeProvider>(clock);
            PixGateway.Clock = clock;
            services.AddSingleton<IPixGateway>(PixGateway);
            services.AddSingleton<IEmailSender>(EmailSender);
            services.AddSingleton<IOptions<DemoOptions>>(new CurrentDemoOptions(this));
            // The real templates, behind a switch that makes them fail.
            var templates = services.Single(d => d.ServiceType == typeof(IEmailRenderer));
            services.Remove(templates);
            services.AddSingleton<IEmailRenderer>(provider => new FailableEmailRenderer(
                (IEmailRenderer)ActivatorUtilities.CreateInstance(provider, templates.ImplementationType!), this));
            // Hashing passwords at full strength makes signing up hundreds of Buyers slow; nothing here tests it.
            services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1);
        });
    }

    /// <summary>The API's DemoMode: whatever <see cref="DemoMode"/> is now, with the seeded Administrator as the demo's.</summary>
    private sealed class CurrentDemoOptions(TicketGateApiFactory factory) : IOptions<DemoOptions>
    {
        public DemoOptions Value => new()
        {
            Enabled = factory.DemoMode,
            FakeBankUrl = new Uri(FakeBankUrl),
            AdminEmail = Admin.AdminArrangement.AdminEmail,
        };
    }

    /// <summary>The API's TimeProvider: whatever <see cref="Clock"/> is now.</summary>
    private sealed class CurrentClock(TicketGateApiFactory factory) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => factory.Clock.GetUtcNow();

        public override TimeZoneInfo LocalTimeZone => factory.Clock.LocalTimeZone;

        public override long TimestampFrequency => factory.Clock.TimestampFrequency;

        public override long GetTimestamp() => factory.Clock.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            factory.Clock.CreateTimer(callback, state, dueTime, period);
    }
}
