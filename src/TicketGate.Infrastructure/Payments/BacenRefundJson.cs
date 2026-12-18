namespace TicketGate.Infrastructure.Payments;

/// <summary>
/// A Devolução in BACEN's Pix API JSON, as the provider returns it and lists it in a webhook under <c>devolucoes</c>.
/// Read leniently (everything nullable): what is missing is the reader's to judge.
/// </summary>
internal sealed record BacenRefundJson(string? Id, string? Status, BacenRefundTimesJson? Horario)
{
    public const string Processing = "EM_PROCESSAMENTO";
    public const string Done = "DEVOLVIDO";
    public const string NotDone = "NAO_REALIZADO";
}

/// <summary>When the Devolução was asked for and, once DEVOLVIDO, when it settled.</summary>
internal sealed record BacenRefundTimesJson(DateTimeOffset? Solicitacao, DateTimeOffset? Liquidacao);
