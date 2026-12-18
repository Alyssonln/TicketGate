using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Payments;

namespace TicketGate.Application.Refunds;

/// <summary>Settings under <c>Refunds</c>.</summary>
public sealed class RefundOptions
{
    public const string Section = "Refunds";

    /// <summary>The refund sweep inside the API (development); production runs it as a scheduled Job instead.</summary>
    public SweepOptions Sweep { get; set; } = new();

    /// <summary>
    /// How long a Refund is left to its own request and the provider's webhook before the sweep looks at it, so it does
    /// not race the request that is still on its way.
    /// </summary>
    public TimeSpan SweepGrace { get; set; } = TimeSpan.FromSeconds(30);
}

public sealed record SettleRefundsCommand;

/// <summary>How many Refunds one sweep found given back, turned down, or asked the provider for.</summary>
public sealed record RefundSweepResult(int Completed, int Failed, int Sent, bool ProviderUnavailable);

/// <summary>
/// The refund sweep: for every Refund still requested past its grace, asks the provider where it stands. One the
/// provider never got (it was down) is asked for now; one it gave back without the webhook arriving is completed.
/// Safe to run anywhere, several at once included: every change is a conditional transition. It stops at the first
/// sign that the provider is down; the next sweep goes on.
/// </summary>
public sealed class SettleRefundsHandler(
    IRefundRepository refunds,
    IPixGateway pixGateway,
    RefundRequests requests,
    IOptions<RefundOptions> options,
    TimeProvider clock) : ICommandHandler<SettleRefundsCommand, RefundSweepResult>
{
    public const int BatchSize = 100;

    public async Task<RefundSweepResult> HandleAsync(SettleRefundsCommand command, CancellationToken cancellationToken)
    {
        var (completed, failed, sent) = (0, 0, 0);
        var requestedBy = clock.GetUtcNow() - options.Value.SweepGrace;

        // One batch per run: what is still processing stays requested, so a loop would only meet it again.
        foreach (var refund in await refunds.ListRequestedAsync(requestedBy, BatchSize, cancellationToken))
        {
            PixRefundStatus? outcome;
            try
            {
                outcome = await pixGateway.GetRefundAsync(refund.EndToEndId, refund.ProviderId, cancellationToken) is { } state
                    ? await requests.RecordAsync(refund, state, cancellationToken) ? state.Status : null
                    : await SendAgainAsync(refund, cancellationToken);
            }
            catch (PixGatewayUnavailableException)
            {
                return new RefundSweepResult(completed, failed, sent, ProviderUnavailable: true);
            }

            if (outcome == PixRefundStatus.Completed)
            {
                completed++;
            }
            else if (outcome == PixRefundStatus.Refused)
            {
                failed++;
            }
        }

        return new RefundSweepResult(completed, failed, sent, ProviderUnavailable: false);

        // The provider never got it: ask for it now. Down again, it stops the sweep like any other call.
        async Task<PixRefundStatus?> SendAgainAsync(Domain.Refunds.Refund refund, CancellationToken token)
        {
            var status = await requests.SendAsync(refund, token)
                ?? throw new PixGatewayUnavailableException("The Pix gateway is down; the refund sweep stops here.");
            sent++;
            return status;
        }
    }
}
