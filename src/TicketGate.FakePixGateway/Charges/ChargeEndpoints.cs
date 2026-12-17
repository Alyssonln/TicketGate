using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using TicketGate.FakePixGateway.Persistence;

namespace TicketGate.FakePixGateway.Charges;

/// <summary>
/// The receiver's (the platform's) side of BACEN's Pix API: create, read and remove Charges, behind the API key
/// (<see cref="ApiKeyMiddleware"/>).
/// </summary>
internal static partial class ChargeEndpoints
{
    private const int MaxExpirationSeconds = 30 * 24 * 60 * 60;

    public static void MapChargeApi(this IEndpointRouteBuilder app)
    {
        var cob = app.MapGroup("/cob/{txid}");
        cob.MapPut("", CreateAsync);
        cob.MapGet("", GetAsync);
        cob.MapPatch("", ReviseAsync);
    }

    /// <summary>
    /// Creates the Charge. The txid is the receiver's, so a retry finds the Charge already there and gets it back
    /// (200). BACEN would treat a different body as a revision; the platform never revises, so it is a conflict.
    /// </summary>
    private static async Task<IResult> CreateAsync(
        string txid,
        CreateChargeRequest request,
        FakePixDbContext db,
        IOptions<FakePixOptions> options,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (Validate(txid, request) is { } invalid)
        {
            return invalid;
        }

        var amount = decimal.Parse(request.Valor!.Original, CultureInfo.InvariantCulture);
        var expiration = request.Calendario!.Expiracao;

        if (await db.Charges.AsNoTracking().SingleOrDefaultAsync(c => c.Txid == txid, cancellationToken) is { } existing)
        {
            return SameCharge(existing, amount, expiration, request.SolicitacaoPagador);
        }

        var now = clock.GetUtcNow();
        var settings = options.Value;
        var location = $"{settings.LocationHost}/qr/{Guid.CreateVersion7(now):N}";
        var charge = new Charge
        {
            Txid = txid,
            CreatedAt = now,
            ExpiresInSeconds = expiration,
            ExpiresAt = now.AddSeconds(expiration),
            Amount = amount,
            PayerRequest = request.SolicitacaoPagador,
            Location = location,
            PixKey = settings.PixKey,
            BrCode = BrCode.Dynamic(location, settings.ReceiverName, settings.ReceiverCity),
            Status = ChargeStatus.Active,
        };
        db.Charges.Add(charge);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        })
        {
            // Two creations raced: the other one won; answer as a retry would.
            db.ChangeTracker.Clear();
            var winner = await db.Charges.AsNoTracking().SingleAsync(c => c.Txid == txid, cancellationToken);
            return SameCharge(winner, amount, expiration, request.SolicitacaoPagador);
        }

        return Results.Created($"/cob/{txid}", ChargeJson.From(charge));
    }

    private static async Task<IResult> GetAsync(string txid, FakePixDbContext db, CancellationToken cancellationToken) =>
        await db.Charges.AsNoTracking().SingleOrDefaultAsync(c => c.Txid == txid, cancellationToken) is { } charge
            ? Results.Ok(ChargeJson.From(charge))
            : PixProblems.ChargeNotFound(txid);

    /// <summary>Removes an active Charge (<c>REMOVIDA_PELO_USUARIO_RECEBEDOR</c>); a paid or removed one stays as it is.</summary>
    private static async Task<IResult> ReviseAsync(
        string txid, ReviseChargeRequest request, FakePixDbContext db, CancellationToken cancellationToken)
    {
        var removedByReceiver = ChargeJson.StatusName(ChargeStatus.RemovedByReceiver);
        if (!string.Equals(request.Status, removedByReceiver, StringComparison.Ordinal))
        {
            return PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest,
                $"A única alteração aceita é o status {removedByReceiver}.");
        }

        var removed = await db.Charges
            .Where(c => c.Txid == txid && c.Status == ChargeStatus.Active)
            .ExecuteUpdateAsync(update => update.SetProperty(c => c.Status, ChargeStatus.RemovedByReceiver), cancellationToken);

        var charge = await db.Charges.AsNoTracking().SingleOrDefaultAsync(c => c.Txid == txid, cancellationToken);
        if (charge is null)
        {
            return PixProblems.ChargeNotFound(txid);
        }

        return removed == 1
            ? Results.Ok(ChargeJson.From(charge))
            : PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest,
                $"A cobrança está {ChargeJson.StatusName(charge.Status)}; só uma cobrança ATIVA pode ser removida.");
    }

    private static IResult SameCharge(Charge existing, decimal amount, int expiration, string? payerRequest) =>
        existing.Amount == amount && existing.ExpiresInSeconds == expiration
        && string.Equals(existing.PayerRequest, payerRequest, StringComparison.Ordinal)
            ? Results.Ok(ChargeJson.From(existing))
            : PixProblems.InvalidOperation(
                StatusCodes.Status409Conflict,
                $"Já existe uma cobrança com o txid {existing.Txid}, com outros dados.");

    private static IResult? Validate(string txid, CreateChargeRequest request)
    {
        if (!TxidPattern().IsMatch(txid))
        {
            return PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest, "O txid deve ter de 26 a 35 letras ou dígitos.");
        }

        if (request.Calendario is not { Expiracao: > 0 and <= MaxExpirationSeconds })
        {
            return PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest,
                "calendario.expiracao deve ser um número positivo de segundos (até 30 dias).");
        }

        if (request.Valor?.Original is not { } original || !AmountPattern().IsMatch(original)
            || decimal.Parse(original, CultureInfo.InvariantCulture) <= 0)
        {
            return PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest,
                "valor.original deve ser um valor positivo com duas casas, como \"37.00\".");
        }

        return request.SolicitacaoPagador is { Length: > 140 }
            ? PixProblems.InvalidOperation(
                StatusCodes.Status400BadRequest, "solicitacaoPagador tem no máximo 140 caracteres.")
            : null;
    }

    [GeneratedRegex("^[a-zA-Z0-9]{26,35}$")]
    private static partial Regex TxidPattern();

    [GeneratedRegex(@"^[0-9]{1,10}\.[0-9]{2}$")]
    private static partial Regex AmountPattern();
}
