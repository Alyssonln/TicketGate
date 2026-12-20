namespace TicketGate.SweepJob;

/// <summary>Not top-level statements: their public <c>Program</c> would clash with the API's in the tests.</summary>
internal static class EntryPoint
{
    /// <summary>One run, then the process ends; a failed one shows as failed in the Job's history.</summary>
    private static async Task<int> Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.AddServiceDefaults();
        builder.AddSweepJob();

        using var host = builder.Build();
        await host.StartAsync();
        var succeeded = await host.Services.GetRequiredService<SweepRun>().RunAsync(
            host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
        await host.StopAsync();
        return succeeded ? 0 : 1;
    }
}
