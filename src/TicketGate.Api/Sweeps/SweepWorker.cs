namespace TicketGate.Api.Sweeps;

/// <summary>
/// Runs a sweep (a use case that settles what is overdue) every <see cref="Interval"/> while the API is up, if
/// <see cref="Enabled"/>: in development. In production the API scales to zero, so these are off there and a
/// scheduled Job runs the same use cases (ADR 0004; the Job itself comes with the deployment, issue #39).
/// </summary>
internal abstract partial class SweepWorker(IServiceScopeFactory scopes, ILogger logger) : BackgroundService
{
    protected abstract string Name { get; }

    protected abstract bool Enabled { get; }

    protected abstract TimeSpan Interval { get; }

    /// <summary>Runs the sweep once, in its own scope.</summary>
    protected abstract Task SweepAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await SweepAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception, Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Sweep} failed; trying again on the next tick")]
    private static partial void LogFailed(ILogger logger, Exception exception, string sweep);
}
