using System.Collections.Concurrent;
using TicketGate.Application.Payments;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Stands in for the Pix provider (the real one has its own contract tests): records every Charge and Devolução the
/// platform asks for and every removal, can hold Pix paid without any webhook, settle or refuse Devoluções, and can
/// be told to be unreachable.
/// </summary>
public sealed class PixGatewayDouble : IPixGateway
{
    private readonly ConcurrentQueue<PixChargeRequest> _created = new();
    private readonly ConcurrentQueue<string> _removed = new();
    private readonly ConcurrentDictionary<string, PixPayment> _paid = new();
    private readonly ConcurrentDictionary<string, PixRefundRequest> _refunds = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _refunded = new();

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>While true, every call fails as if the provider were down.</summary>
    public bool Unavailable { get; set; }

    /// <summary>While true, the provider turns down every Devolução asked for.</summary>
    public bool RefusesRefunds { get; set; }

    public IReadOnlyList<PixChargeRequest> Created => [.. _created];

    public IReadOnlyList<string> Removed => [.. _removed];

    /// <summary>The Devoluções the provider accepted, one per id however often they were asked for.</summary>
    public IReadOnlyList<PixRefundRequest> Refunds => [.. _refunds.Values];

    public static string BrCodeFor(string txid) => $"00020101021226-copia-e-cola-de-{txid}-6304ABCD";

    /// <summary>The Charge was paid at the provider, but its webhook never reached the platform.</summary>
    public void PayWithoutWebhook(string txid, string endToEndId, DateTimeOffset paidAt)
    {
        var request = _created.Last(c => c.Txid == txid);
        _paid[txid] = new PixPayment(endToEndId, txid, request.Amount, paidAt);
    }

    /// <summary>The provider gave the Pix back (DEVOLVIDO), whether or not the platform hears of it by webhook.</summary>
    public void CompleteRefund(string refundId, DateTimeOffset at) => _refunded[refundId] = at;

    public Task<PixCharge> CreateChargeAsync(PixChargeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfUnavailable();
        _created.Enqueue(request);
        return Task.FromResult(new PixCharge(request.Txid, BrCodeFor(request.Txid), Clock.GetUtcNow() + request.Lifetime));
    }

    public Task<PixChargeState?> GetChargeAsync(string txid, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        if (_created.All(c => c.Txid != txid))
        {
            return Task.FromResult<PixChargeState?>(null);
        }

        return Task.FromResult<PixChargeState?>(_paid.TryGetValue(txid, out var pix)
            ? new PixChargeState(txid, PixChargeStatus.Completed, [pix])
            : new PixChargeState(txid, _removed.Contains(txid) ? PixChargeStatus.Removed : PixChargeStatus.Active, []));
    }

    public Task RemoveChargeAsync(string txid, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        _removed.Enqueue(txid);
        return Task.CompletedTask;
    }

    public Task<PixRefundState> RequestRefundAsync(PixRefundRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfUnavailable();
        if (RefusesRefunds)
        {
            return Task.FromResult(new PixRefundState(request.RefundId, PixRefundStatus.Refused, null));
        }

        _refunds.TryAdd(request.RefundId, request);
        return Task.FromResult(StateOf(request.RefundId));
    }

    public Task<PixRefundState?> GetRefundAsync(string endToEndId, string refundId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        return Task.FromResult(_refunds.ContainsKey(refundId) ? StateOf(refundId) : null);
    }

    public void Reset()
    {
        _created.Clear();
        _removed.Clear();
        _paid.Clear();
        _refunds.Clear();
        _refunded.Clear();
        Unavailable = false;
        RefusesRefunds = false;
    }

    private PixRefundState StateOf(string refundId) => _refunded.TryGetValue(refundId, out var at)
        ? new PixRefundState(refundId, PixRefundStatus.Completed, at)
        : new PixRefundState(refundId, PixRefundStatus.Processing, null);

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new PixGatewayUnavailableException("The Pix gateway double is set to be unavailable.");
        }
    }
}
