using TicketGate.Application.Abstractions;
using TicketGate.Application.Refunds;

namespace TicketGate.Application.Payments;

/// <summary>The provider's webhook as it arrived: the raw body and the headers that vouch for it.</summary>
public sealed record ReceivePixWebhookCommand(string Body, string? Timestamp, string? Signature);

/// <summary>
/// The provider says Charges were paid, each Pix applied on its own (<see cref="PixPayments"/>), and Devoluções were
/// done (<see cref="RefundRequests"/>): each once, however many times it is said. A failure throws, so the provider
/// gets a 5xx and tries again.
/// </summary>
public sealed class ReceivePixWebhookHandler(IPixWebhookReader reader, PixPayments payments, RefundRequests refunds)
    : ICommandHandler<ReceivePixWebhookCommand, Result>
{
    public async Task<Result> HandleAsync(ReceivePixWebhookCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        switch (reader.Read(command.Body, command.Timestamp, command.Signature))
        {
            case PixWebhookReading.Payments received:
                foreach (var pix in received.Pix)
                {
                    await payments.ApplyAsync(pix, PixSource.Webhook, cancellationToken);
                }

                foreach (var refund in received.Refunds)
                {
                    await refunds.CompleteAsync(refund, cancellationToken);
                }

                return Result.Success();
            case PixWebhookReading.Malformed:
                return Result.Fail(PaymentFailures.Malformed);
            default:
                return Result.Fail(PaymentFailures.NotAuthentic);
        }
    }
}

internal static class PaymentFailures
{
    public static readonly Failure NotAuthentic =
        new(FailureKind.Unauthorized, "WebhookNotAuthentic", "Assinatura do webhook ausente, inválida ou expirada.");

    public static readonly Failure Malformed =
        new(FailureKind.Validation, "WebhookMalformed", "O corpo do webhook não está no formato esperado.");
}
