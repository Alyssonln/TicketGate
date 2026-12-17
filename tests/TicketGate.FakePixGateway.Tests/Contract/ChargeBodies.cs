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
