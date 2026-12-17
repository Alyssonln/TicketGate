using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Persistence;
using TicketGate.FakePixGateway.Webhooks;

namespace TicketGate.FakePixGateway.FakeBank;

/// <summary>
/// The Fake Bank: plays the payer's bank app for the demo. Its page shows a Charge with a "Pagar" button; the same
/// payment is an endpoint for automated tests. It is the payer's side, so it takes no API key.
/// </summary>
internal static class FakeBankEndpoints
{
    /// <summary>A fictitious ISPB for the payer's bank (real ones identify real institutions).</summary>
    private const string FakeBankIspb = "99999999";

    private const string Alphanumerics = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    public static void MapFakeBank(this IEndpointRouteBuilder app)
    {
        app.MapGet("/simulador/{txid}", PageAsync);
        app.MapPost("/simulador/cob/{txid}/pagar", PayAsync);
    }

    /// <summary>
    /// Pays the Charge if it is active and not expired. The check and the change are one conditional UPDATE, so of
    /// two payments at the same time only one goes through; the webhook to the platform is queued with it.
    /// </summary>
    private static async Task<IResult> PayAsync(
        string txid, FakePixDbContext db, WebhookDispatcher webhooks, TimeProvider clock, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var endToEndId = NewEndToEndId(now);

        var pix = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var paid = await db.Charges
                .Where(c => c.Txid == txid && c.Status == ChargeStatus.Active && c.ExpiresAt > now)
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(c => c.Status, ChargeStatus.Completed)
                        .SetProperty(c => c.EndToEndId, endToEndId)
                        .SetProperty(c => c.PaidAt, now),
                    cancellationToken);
            if (paid == 0)
            {
                return null;
            }

            var amount = await db.Charges.Where(c => c.Txid == txid).Select(c => c.Amount).SingleAsync(cancellationToken);
            var received = new PixJson(endToEndId, txid, ChargeJson.Money(amount), now);
            webhooks.Enqueue(received);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return received;
        });

        if (pix is not null)
        {
            return Results.Ok(pix);
        }

        var charge = await db.Charges.AsNoTracking().SingleOrDefaultAsync(c => c.Txid == txid, cancellationToken);
        if (charge is null)
        {
            return PixProblems.ChargeNotFound(txid);
        }

        return PixProblems.InvalidOperation(
            StatusCodes.Status409Conflict,
            charge.Status == ChargeStatus.Active
                ? "A cobrança expirou e não pode mais ser paga."
                : $"A cobrança está {ChargeJson.StatusName(charge.Status)} e não pode ser paga.");
    }

    private static async Task<IResult> PageAsync(
        string txid,
        FakePixDbContext db,
        IOptions<FakePixOptions> options,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var charge = await db.Charges.AsNoTracking().SingleOrDefaultAsync(c => c.Txid == txid, cancellationToken);
        if (charge is null)
        {
            return Results.Content(
                Layout("Cobrança não encontrada", "<p>Não há cobrança com esse identificador.</p>"),
                "text/html; charset=utf-8",
                statusCode: StatusCodes.Status404NotFound);
        }

        return Results.Content(Layout("Banco Simulado", Body(charge, options.Value, clock.GetUtcNow())), "text/html; charset=utf-8");
    }

    /// <summary>"E" + payer's ISPB + yyyyMMddHHmm (UTC) + 11 random characters: 32 in all, as in the SPI.</summary>
    private static string NewEndToEndId(DateTimeOffset now) =>
        $"E{FakeBankIspb}{now.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture)}"
        + RandomNumberGenerator.GetString(Alphanumerics, 11);

    private static string Body(Charge charge, FakePixOptions options, DateTimeOffset now)
    {
        var html = HtmlEncoder.Default;
        var amount = $"R$ {charge.Amount.ToString("N2", Brazil)}";
        var request = charge.PayerRequest is { } text ? $"<p class=\"request\">{html.Encode(text)}</p>" : "";

        string action;
        if (charge.Status == ChargeStatus.Completed)
        {
            action = $"<p class=\"done\">Pago. Identificador da transação: <code>{html.Encode(charge.EndToEndId ?? "")}</code></p>";
        }
        else if (charge.Status != ChargeStatus.Active)
        {
            action = "<p class=\"refused\">Esta cobrança foi removida e não pode ser paga.</p>";
        }
        else if (charge.IsExpiredAt(now))
        {
            action = "<p class=\"refused\">Esta cobrança expirou e não pode mais ser paga.</p>";
        }
        else
        {
            // The txid is [a-zA-Z0-9]{26,35} (checked on creation): safe inside the script.
            action = $$"""
                <button id="pay" type="button">Pagar {{html.Encode(amount)}}</button>
                <p id="outcome" role="status"></p>
                <script>
                  document.getElementById('pay').addEventListener('click', async (event) => {
                    event.target.disabled = true;
                    const response = await fetch('/simulador/cob/{{charge.Txid}}/pagar', { method: 'POST' });
                    if (response.ok) { location.reload(); return; }
                    const problem = await response.json();
                    document.getElementById('outcome').textContent = problem.detail ?? 'Não foi possível pagar.';
                    event.target.disabled = false;
                  });
                </script>
                """;
        }

        return $"""
            <p class="label">Você está pagando</p>
            <p class="amount">{html.Encode(amount)}</p>
            <p>para <strong>{html.Encode(options.ReceiverName)}</strong></p>
            {request}
            {action}
            <p class="note">Banco de demonstração: nenhum dinheiro de verdade é movimentado.</p>
            """;
    }

    private static string Layout(string title, string body) => $$"""
        <!DOCTYPE html>
        <html lang="pt-BR">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <title>{{HtmlEncoder.Default.Encode(title)}}</title>
          <style>
            body { font-family: system-ui, sans-serif; background: #f4f4f5; color: #18181b; margin: 0; }
            main { max-width: 22rem; margin: 3rem auto; background: #fff; border-radius: 12px; padding: 1.5rem;
                   box-shadow: 0 1px 3px rgb(0 0 0 / 0.1); }
            h1 { font-size: 1rem; margin: 0 0 1rem; color: #52525b; }
            .label, .note { color: #71717a; font-size: 0.875rem; }
            .amount { font-size: 2rem; font-weight: 700; margin: 0.25rem 0; }
            .done { color: #15803d; } .refused { color: #b91c1c; }
            button { width: 100%; padding: 0.75rem; font-size: 1rem; font-weight: 600; border: 0; border-radius: 8px;
                     background: #18181b; color: #fff; cursor: pointer; }
            button:disabled { opacity: 0.5; }
            code { word-break: break-all; }
          </style>
        </head>
        <body>
          <main>
            <h1>🏦 {{HtmlEncoder.Default.Encode(title)}}</h1>
            {{body}}
          </main>
        </body>
        </html>
        """;
}
