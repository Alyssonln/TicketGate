namespace TicketGate.FakePixGateway.FakeBank;

/// <summary>
/// The chaos mode (only with <see cref="FakePixOptions.DemoMode"/>): how a payment on the Fake Bank misbehaves, to
/// show the platform stays right through what real Pix integrations go through.
/// </summary>
/// <param name="Duplicado">The webhook is delivered twice, the same Pix in both.</param>
/// <param name="ForaDeOrdem">
/// The webhook is held back for <see cref="ChaosOptions.OutOfOrderHold"/>, so the ones queued after it (other
/// payments, or its own duplicate) reach the platform first.
/// </param>
/// <param name="AtrasoSegundos">The webhook is first sent this many seconds after the payment.</param>
/// <param name="AposExpiracao">The Charge is paid even if it expired (a removed or paid one still is not).</param>
internal sealed record ChaosRequest(bool Duplicado, bool ForaDeOrdem, int? AtrasoSegundos, bool AposExpiracao)
{
    /// <summary>An ordinary payment: what a payment without a body asks for.</summary>
    public static readonly ChaosRequest None = new(false, false, null, false);

    /// <summary>Whether it asks for any misbehaviour at all (an empty request is an ordinary payment).</summary>
    public bool IsRequested => Duplicado || ForaDeOrdem || AtrasoSegundos is not (null or 0) || AposExpiracao;
}
