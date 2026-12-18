using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;

namespace TicketGate.Api.Sweeps;

/// <summary>
/// Refuses the cancellation requests still pending when their Event starts
/// (<see cref="RefuseStartedCancellationRequestsHandler"/>), where <c>Cancellations:Sweep:Enabled</c>.
/// </summary>
internal sealed partial class CancellationSweepWorker(
    IServiceScopeFactory scopes,
    IOptions<CancellationOptions> options,
    ILogger<CancellationSweepWorker> logger) : SweepWorker(scopes, logger)
{
    protected override string Name => "cancellation sweep";

    protected override bool Enabled => options.Value.Sweep.Enabled;

    protected override TimeSpan Interval => options.Value.Sweep.Interval;

    protected override async Task SweepAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var refused = await services
            .GetRequiredService<ICommandHandler<RefuseStartedCancellationRequestsCommand, int>>()
            .HandleAsync(new RefuseStartedCancellationRequestsCommand(), cancellationToken);
        if (refused > 0)
        {
            LogRefused(logger, refused);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cancellation sweep: {Refused} requests refused as their Event started")]
    private static partial void LogRefused(ILogger logger, int refused);
}
