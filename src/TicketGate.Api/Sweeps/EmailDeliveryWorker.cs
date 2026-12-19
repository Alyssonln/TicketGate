using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Emails;

namespace TicketGate.Api.Sweeps;

/// <summary>
/// Delivers the e-mail outbox (<see cref="SendPendingEmailsHandler"/>) every few seconds, where
/// <c>Emails:Delivery:Enabled</c>: in development, into Mailpit. The public demo sends nothing.
/// </summary>
internal sealed partial class EmailDeliveryWorker(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    ILogger<EmailDeliveryWorker> logger) : SweepWorker(scopes, logger)
{
    protected override string Name => "e-mail delivery";

    protected override bool Enabled => options.Value.Delivery.Enabled;

    protected override TimeSpan Interval => options.Value.Delivery.Interval;

    protected override async Task SweepAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var delivery = await services
            .GetRequiredService<ICommandHandler<SendPendingEmailsCommand, EmailDeliveryResult>>()
            .HandleAsync(new SendPendingEmailsCommand(), cancellationToken);
        if (delivery is not { Sent: 0, Failed: 0 })
        {
            LogDelivered(logger, delivery.Sent, delivery.Failed);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail delivery: {Sent} sent, {Failed} failed")]
    private static partial void LogDelivered(ILogger logger, int sent, int failed);
}
