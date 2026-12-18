using System.Collections.Concurrent;
using TicketGate.Application.Payments;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Stands in for the Pix provider (the real one has its own contract tests): records every Charge the platform
/// asks for and every removal, can hold Pix paid without any webhook, and can be told to be unreachable.
/// </summary>
public sealed class PixGatewayDouble : IPixGateway
{
    private readonly ConcurrentQueue<PixChargeRequest> _created = new();
    private readonly ConcurrentQueue<string> _removed = new();
    private readonly ConcurrentDictionary<string, PixPayment> _paid = new();

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>While true, every call fails as if the provider were down.</summary>
    public bool Unavailable { get; set; }

    public IReadOnlyList<PixChargeRequest> Created => [.. _created];

    public IReadOnlyList<string> Removed => [.. _removed];

    public static string BrCodeFor(string txid) => $"00020101021226-copia-e-cola-de-{txid}-6304ABCD";

    /// <summary>The Charge was paid at the provider, but its webhook never reached the platform.</summary>
    public void PayWithoutWebhook(string txid, string endToEndId, DateTimeOffset paidAt)
    {
        var request = _created.Last(c => c.Txid == txid);
        _paid[txid] = new PixPayment(endToEndId, txid, request.Amount, paidAt);
    }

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

    public void Reset()
    {
        _created.Clear();
        _removed.Clear();
        _paid.Clear();
        Unavailable = false;
    }

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new PixGatewayUnavailableException("The Pix gateway double is set to be unavailable.");
        }
    }
}
