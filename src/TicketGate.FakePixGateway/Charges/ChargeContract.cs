using System.Globalization;
using System.Text.Json.Serialization;

namespace TicketGate.FakePixGateway.Charges;

// The JSON of BACEN's Pix API (openapi.yaml v2.10.0, schemas CobPut, CobCompleta, Pix), in Portuguese as there.
// Amounts travel as strings with two decimals ("37.00"), never as numbers.

/// <summary>Body of <c>PUT /cob/{txid}</c>.</summary>
internal sealed record CreateChargeRequest(CalendarRequest? Calendario, AmountJson? Valor, string? SolicitacaoPagador);

/// <summary>Seconds the Charge lives for, from its creation.</summary>
internal sealed record CalendarRequest(int Expiracao);

/// <summary>Body of <c>PATCH /cob/{txid}</c>: the only change the gateway takes is the receiver's removal.</summary>
internal sealed record ReviseChargeRequest(string? Status);

internal sealed record AmountJson(string Original);

internal sealed record CalendarJson(DateTimeOffset Criacao, int Expiracao);

internal sealed record LocationJson(long Id, string Location, string TipoCob);

/// <summary>A Pix received, as listed in a Charge and returned by the Fake Bank.</summary>
internal sealed record PixJson(string EndToEndId, string Txid, string Valor, DateTimeOffset Horario);

/// <summary>A Pix in a webhook with the Devoluções of it that were concluded (BACEN's <c>devolucoes</c>).</summary>
internal sealed record PixWithRefundsJson(
    string EndToEndId, string Txid, string Valor, DateTimeOffset Horario, IReadOnlyList<Refunds.RefundJson> Devolucoes);

internal sealed record ChargeJson(
    CalendarJson Calendario,
    string Txid,
    int Revisao,
    LocationJson Loc,
    string Location,
    string Status,
    AmountJson Valor,
    string Chave,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SolicitacaoPagador,
    string PixCopiaECola,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PixJson>? Pix)
{
    public static ChargeJson From(Charge charge) => new(
        new CalendarJson(charge.CreatedAt, charge.ExpiresInSeconds),
        charge.Txid,
        Revisao: 0,
        new LocationJson(charge.Id, charge.Location, "cob"),
        charge.Location,
        StatusName(charge.Status),
        new AmountJson(Money(charge.Amount)),
        charge.PixKey,
        charge.PayerRequest,
        charge.BrCode,
        charge is { EndToEndId: { } endToEndId, PaidAt: { } paidAt }
            ? [new PixJson(endToEndId, charge.Txid, Money(charge.Amount), paidAt)]
            : null);

    public static string StatusName(ChargeStatus status) => status switch
    {
        ChargeStatus.Active => "ATIVA",
        ChargeStatus.Completed => "CONCLUIDA",
        ChargeStatus.RemovedByReceiver => "REMOVIDA_PELO_USUARIO_RECEBEDOR",
        ChargeStatus.RemovedByPsp => "REMOVIDA_PELO_PSP",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    public static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
