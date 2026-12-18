using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Persistence;
using TicketGate.FakePixGateway.Webhooks;

namespace TicketGate.FakePixGateway.Refunds;

/// <summary>BACEN's request for a Devolução: the amount, as a string with two decimals.</summary>
internal sealed record RequestRefundRequest(string? Valor);

internal sealed record RefundTimesJson(DateTimeOffset Solicitacao, [property: System.Text.Json.Serialization.JsonIgnore(
    Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? Liquidacao);

/// <summary>A Devolução as BACEN's Pix API shows it.</summary>
internal sealed record RefundJson(string Id, string RtrId, string Valor, RefundTimesJson Horario, string Status)
{
    public const string Processing = "EM_PROCESSAMENTO";
    public const string Done = "DEVOLVIDO";

    public static RefundJson From(Refund refund, DateTimeOffset now) => refund.IsDoneAt(now)
        ? new(refund.RefundId, refund.ReturnId, ChargeJson.Money(refund.Amount), new(refund.RequestedAt, refund.CompletesAt), Done)
        : new(refund.RefundId, refund.ReturnId, ChargeJson.Money(refund.Amount), new(refund.RequestedAt, null), Processing);
}

/// <summary>
/// BACEN's Devolução (<c>/pix/{e2eid}/devolucao/{id}</c>): the platform gives back part or all of a Pix it received.
/// A Devolução is processing for <see cref="FakePixOptions.RefundProcessingTime"/>, then DEVOLVIDO, and the webhook
/// that says so is queued with it, due at that moment.
/// </summary>
internal static partial class RefundEndpoints
{
    /// <summary>A fictitious ISPB for the receiver's bank (where Devoluções start from).</summary>
    private const string ReceiverIspb = "88888888";
    private const string Alphanumerics = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public static void MapRefundApi(this IEndpointRouteBuilder app)
    {
        var refund = app.MapGroup("/pix/{e2eid}/devolucao/{id}");
        refund.MapPut("", RequestAsync);
        refund.MapGet("", GetAsync);
    }

    /// <summary>
    /// Starts a Devolução. The Pix's Charge row is locked first, so two Devoluções of the same Pix at the same time
    /// cannot give back more than it brought in together. Requesting the same id again returns it (200).
    /// </summary>
    private static async Task<IResult> RequestAsync(
        string e2eid,
        string id,
        RequestRefundRequest request,
        FakePixDbContext db,
        WebhookDispatcher webhooks,
        IOptions<FakePixOptions> options,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!RefundIdPattern().IsMatch(id))
        {
            return PixProblems.InvalidRefund("O id da devolução tem de 1 a 35 letras e números.");
        }

        if (!decimal.TryParse(request.Valor, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount <= 0
            || decimal.Round(amount, 2) != amount)
        {
            return PixProblems.InvalidRefund("O valor da devolução deve ser positivo, com até duas casas decimais.");
        }

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Not composed (no Single in SQL), so the lock clause stays the statement's own.
            var charge = (await db.Charges
                .FromSql($"""SELECT * FROM "Charges" WHERE "EndToEndId" = {e2eid} FOR UPDATE""")
                .AsNoTracking()
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (charge is not { Status: ChargeStatus.Completed, PaidAt: { } paidAt })
            {
                return PixProblems.PixNotFound(e2eid);
            }

            var now = clock.GetUtcNow();
            var earlier = await db.Refunds.AsNoTracking().Where(r => r.EndToEndId == e2eid).ToListAsync(cancellationToken);
            if (earlier.SingleOrDefault(r => r.RefundId == id) is { } existing)
            {
                return existing.Amount == amount
                    ? Results.Ok(RefundJson.From(existing, now))
                    : PixProblems.InvalidRefund("Já existe uma devolução com esse id e outro valor.", StatusCodes.Status409Conflict);
            }

            if (earlier.Sum(r => r.Amount) + amount > charge.Amount)
            {
                return PixProblems.InvalidRefund("O valor ultrapassa o que ainda pode ser devolvido deste Pix.");
            }

            var refund = new Refund
            {
                EndToEndId = e2eid,
                RefundId = id,
                ReturnId = NewReturnId(now),
                Amount = amount,
                RequestedAt = now,
                CompletesAt = now + options.Value.RefundProcessingTime,
            };
            db.Refunds.Add(refund);

            // BACEN reports a concluded Devolução inside the Pix it gives back.
            var done = RefundJson.From(refund, refund.CompletesAt);
            webhooks.Enqueue(
                new PixWithRefundsJson(e2eid, charge.Txid, ChargeJson.Money(charge.Amount), paidAt, [done]),
                dueAt: refund.CompletesAt);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Results.Created($"/pix/{e2eid}/devolucao/{id}", RefundJson.From(refund, now));
        });
    }

    private static async Task<IResult> GetAsync(
        string e2eid, string id, FakePixDbContext db, TimeProvider clock, CancellationToken cancellationToken) =>
        await db.Refunds.AsNoTracking().SingleOrDefaultAsync(r => r.EndToEndId == e2eid && r.RefundId == id, cancellationToken)
            is { } refund
            ? Results.Ok(RefundJson.From(refund, clock.GetUtcNow()))
            : PixProblems.RefundNotFound(e2eid, id);

    /// <summary>"D" + receiver's ISPB + yyyyMMddHHmm (UTC) + 11 random characters: 32 in all, as in the SPI.</summary>
    private static string NewReturnId(DateTimeOffset now) =>
        $"D{ReceiverIspb}{now.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture)}"
        + RandomNumberGenerator.GetString(Alphanumerics, 11);

    [GeneratedRegex("^[a-zA-Z0-9]{1,35}$")]
    private static partial Regex RefundIdPattern();
}
