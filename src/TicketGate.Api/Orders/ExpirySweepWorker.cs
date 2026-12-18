using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;

namespace TicketGate.Api.Orders;

/// <summary>
/// Runs the expiry sweep every <see cref="ExpirySweepOptions.Interval"/> while the API is up (development). In
/// production the API scales to zero, so this is off there and a scheduled Job runs the same use case (ADR 0004;
/// the Job itself comes with the deployment, issue #39).
/// </summary>
internal sealed partial class ExpirySweepWorker(
    IServiceScopeFactory scopes,
    IOptions<OrderOptions> options,
    ILogger<ExpirySweepWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value.ExpirySweep;
        if (!settings.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(settings.Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sweep = await scope.ServiceProvider
                    .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
                    .HandleAsync(new ExpireOverdueOrdersCommand(), stoppingToken);
                if (sweep is not { Expired: 0, Paid: 0, ProviderUnavailable: false })
                {
                    LogSwept(logger, sweep.Expired, sweep.Paid, sweep.ProviderUnavailable);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expiry sweep: {Expired} expired, {Paid} found paid, stopped for the Pix provider: {ProviderUnavailable}")]
    private static partial void LogSwept(ILogger logger, int expired, int paid, bool providerUnavailable);

    [LoggerMessage(Level = LogLevel.Error, Message = "The expiry sweep failed; trying again on the next tick")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
