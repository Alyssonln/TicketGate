using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Refunds;

namespace TicketGate.Api.Sweeps;

/// <summary>The refund sweep (<see cref="SettleRefundsHandler"/>), where <c>Refunds:Sweep:Enabled</c>.</summary>
internal sealed partial class RefundSweepWorker(
    IServiceScopeFactory scopes,
    IOptions<RefundOptions> options,
    ILogger<RefundSweepWorker> logger) : SweepWorker(scopes, logger)
{
    protected override string Name => "refund sweep";

    protected override bool Enabled => options.Value.Sweep.Enabled;

    protected override TimeSpan Interval => options.Value.Sweep.Interval;

    protected override async Task SweepAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sweep = await services
            .GetRequiredService<ICommandHandler<SettleRefundsCommand, RefundSweepResult>>()
            .HandleAsync(new SettleRefundsCommand(), cancellationToken);
        if (sweep is not { Completed: 0, Failed: 0, Sent: 0, ProviderUnavailable: false })
        {
            LogSwept(logger, sweep.Completed, sweep.Failed, sweep.Sent, sweep.ProviderUnavailable);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Refund sweep: {Completed} given back, {Failed} turned down, {Sent} sent, stopped for the Pix provider: {ProviderUnavailable}")]
    private static partial void LogSwept(ILogger logger, int completed, int failed, int sent, bool providerUnavailable);
}
