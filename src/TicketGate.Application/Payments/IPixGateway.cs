namespace TicketGate.Application.Payments;

/// <summary>What the platform asks the Gateway for: a Charge of <see cref="Amount"/> reais, payable for <see cref="Lifetime"/>.</summary>
/// <param name="Txid">The platform's id for the Charge (the Order's id): creating it again returns the same Charge.</param>
/// <param name="Amount">In reais.</param>
/// <param name="Lifetime">How long it can be paid for, from its creation.</param>
/// <param name="Description">Shown to the payer, e.g. "Pedido TG-7K3Q9X".</param>
public sealed record PixChargeRequest(string Txid, decimal Amount, TimeSpan Lifetime, string Description);

/// <summary>A Charge as issued: the "copia e cola" (also what the QR encodes) and when it stops being payable.</summary>
public sealed record PixCharge(string Txid, string PixCopiaECola, DateTimeOffset ExpiresAt);

/// <summary>Where a Charge stands at the provider: <see cref="PixChargeStatus.Completed"/> once paid.</summary>
public enum PixChargeStatus
{
    Active,
    Completed,
    Removed,
}

/// <summary>A Charge as the provider has it now, with the Pix that paid it (BACEN lists them under <c>pix</c>).</summary>
public sealed record PixChargeState(string Txid, PixChargeStatus Status, IReadOnlyList<PixPayment> Payments);

/// <summary>A Devolução asked of the provider: give back <see cref="Amount"/> reais of the Pix <see cref="EndToEndId"/>.</summary>
/// <param name="RefundId">The platform's id for it: asking again with it never gives back twice.</param>
public sealed record PixRefundRequest(string EndToEndId, string RefundId, decimal Amount);

/// <summary>Where a Devolução stands at the provider.</summary>
public enum PixRefundStatus
{
    /// <summary>Accepted, not given back yet (BACEN: EM_PROCESSAMENTO).</summary>
    Processing,

    /// <summary>Given back (BACEN: DEVOLVIDO).</summary>
    Completed,

    /// <summary>Turned down: the provider will not give it back as asked.</summary>
    Refused,
}

public sealed record PixRefundState(string RefundId, PixRefundStatus Status, DateTimeOffset? CompletedAt);

/// <summary>
/// Port: the Pix provider. The platform talks to it only through this, so the Fake Pix Gateway can be swapped
/// for a real one. Failures to reach it throw <see cref="PixGatewayUnavailableException"/>.
/// </summary>
public interface IPixGateway
{
    Task<PixCharge> CreateChargeAsync(PixChargeRequest request, CancellationToken cancellationToken);

    /// <summary>The Charge as the provider has it now; null if it has none with this txid.</summary>
    Task<PixChargeState?> GetChargeAsync(string txid, CancellationToken cancellationToken);

    /// <summary>Removes an unpaid Charge; one already paid or removed is left as it is.</summary>
    Task RemoveChargeAsync(string txid, CancellationToken cancellationToken);

    /// <summary>Asks for a Devolução (again, with the same id, returns the same one).</summary>
    Task<PixRefundState> RequestRefundAsync(PixRefundRequest request, CancellationToken cancellationToken);

    /// <summary>The Devolução as the provider has it now; null if it was never asked for.</summary>
    Task<PixRefundState?> GetRefundAsync(string endToEndId, string refundId, CancellationToken cancellationToken);
}

/// <summary>The Gateway did not answer, or answered something the platform cannot use.</summary>
public sealed class PixGatewayUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
