namespace TicketGate.FakePixGateway.Tests.Contract;

// The JSON contract of BACEN's Pix API ("cob"), as a client of the gateway sees it. Amounts are strings.

public sealed record CreateChargeBody(CalendarBody Calendario, AmountBody Valor, string? SolicitacaoPagador = null);

public sealed record CalendarBody(int Expiracao, DateTimeOffset? Criacao = null);

public sealed record AmountBody(string Original);

public sealed record LocationBody(long Id, string Location, string TipoCob);

public sealed record PixBody(string EndToEndId, string Txid, string Valor, DateTimeOffset Horario);

public sealed record ChargeBody(
    CalendarBody Calendario,
    string Txid,
    int Revisao,
    LocationBody Loc,
    string Location,
    string Status,
    AmountBody Valor,
    string Chave,
    string? SolicitacaoPagador,
    string PixCopiaECola,
    IReadOnlyList<PixBody>? Pix);

public sealed record RemoveChargeBody(string Status);

// BACEN's Devolução ("pix/{e2eid}/devolucao/{id}").

public sealed record RequestRefundBody(string Valor);

public sealed record RefundTimesBody(DateTimeOffset Solicitacao, DateTimeOffset? Liquidacao = null);

public sealed record RefundBody(string Id, string RtrId, string Valor, RefundTimesBody Horario, string Status);

/// <summary>A Pix in a webhook, with the Devoluções of it that were concluded.</summary>
public sealed record PixWithRefundsBody(
    string EndToEndId, string Txid, string Valor, DateTimeOffset Horario, IReadOnlyList<RefundBody>? Devolucoes);

// The Fake Bank's chaos mode (only with DemoMode): the body of "/simulador/cob/{txid}/pagar".

public sealed record ChaosBody(
    bool Duplicado = false, bool ForaDeOrdem = false, int? AtrasoSegundos = null, bool AposExpiracao = false);
