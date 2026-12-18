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
}

/// <summary>The Gateway did not answer, or answered something the platform cannot use.</summary>
public sealed class PixGatewayUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
