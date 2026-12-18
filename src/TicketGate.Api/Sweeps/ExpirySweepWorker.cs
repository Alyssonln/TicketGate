using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;

namespace TicketGate.Api.Sweeps;

/// <summary>The expiry sweep (<see cref="ExpireOverdueOrdersHandler"/>), where <c>Orders:ExpirySweep:Enabled</c>.</summary>
internal sealed partial class ExpirySweepWorker(
    IServiceScopeFactory scopes,
    IOptions<OrderOptions> options,
    ILogger<ExpirySweepWorker> logger) : SweepWorker(scopes, logger)
{
    protected override string Name => "expiry sweep";

    protected override bool Enabled => options.Value.ExpirySweep.Enabled;

    protected override TimeSpan Interval => options.Value.ExpirySweep.Interval;

    protected override async Task SweepAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sweep = await services
            .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
            .HandleAsync(new ExpireOverdueOrdersCommand(), cancellationToken);
        if (sweep is not { Expired: 0, Paid: 0, ProviderUnavailable: false })
        {
            LogSwept(logger, sweep.Expired, sweep.Paid, sweep.ProviderUnavailable);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expiry sweep: {Expired} expired, {Paid} found paid, stopped for the Pix provider: {ProviderUnavailable}")]
    private static partial void LogSwept(ILogger logger, int expired, int paid, bool providerUnavailable);
}
