using Microsoft.Playwright;

namespace TicketGate.EndToEndTests.Infrastructure;

/// <summary>
/// One headless Chromium for the browser tests. Installs the build this Playwright version drives if it is not there
/// yet (a no-op otherwise), so a clone only needs <c>dotnet test</c>.
/// </summary>
public sealed class Chromium : IAsyncLifetime
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async ValueTask InitializeAsync()
    {
        var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Playwright could not install Chromium (exit code {exitCode}).");
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
    }

    /// <summary>Someone's own browser (their cookies, nobody else's), on the SPA at <paramref name="spa"/>.</summary>
    public async Task<BrowserSession> OpenAsync(Uri spa, string who)
    {
        var context = await (_browser ?? throw new InvalidOperationException("The browser has not started."))
            .NewContextAsync(new BrowserNewContextOptions
            {
                BaseURL = spa.ToString(),
                Locale = "pt-BR",
                TimezoneId = "America/Sao_Paulo",
            });
        await context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true });
        return new BrowserSession(context, await context.NewPageAsync(), who);
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }
}

/// <summary>
/// A person's browser session. When its test fails, what happened in it is kept as a Playwright trace (CI uploads it;
/// open it at trace.playwright.dev).
/// </summary>
public sealed class BrowserSession(IBrowserContext context, IPage page, string who) : IAsyncDisposable
{
    /// <summary>Where the traces of failed tests go, under the test's output directory.</summary>
    private static readonly string Traces = Path.Combine(AppContext.BaseDirectory, "playwright-traces");

    public IPage Page => page;

    /// <summary>The tab <paramref name="open"/> opens.</summary>
    public Task<IPage> NewTabAsync(Func<Task> open) => context.RunAndWaitForPageAsync(open);

    public async ValueTask DisposeAsync()
    {
        var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        var test = TestContext.Current.TestMethod?.MethodName ?? "unknown";
        await context.Tracing.StopAsync(failed
            ? new TracingStopOptions { Path = Path.Combine(Traces, $"{test}-{who}.zip") }
            : new TracingStopOptions());
        await context.DisposeAsync();
    }
}
