using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API in memory against the given PostgreSQL connection string.
/// The clock is replaced by a <see cref="FakeTimeProvider"/> the tests control.
/// </summary>
public class TicketGateApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset InitialTime = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Clock { get; } = new(InitialTime);

    /// <summary>Optional directory served as the API's web root (where the built SPA lives in production).</summary>
    public string? WebRoot { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:ticketgate", connectionString);

        if (WebRoot is not null)
        {
            builder.UseWebRoot(WebRoot);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}
