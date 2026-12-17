using Microsoft.Extensions.Options;

namespace TicketGate.FakePixGateway.Webhooks;

/// <summary>
/// Delivers the webhooks that are due, every <see cref="WebhookOptions.PollInterval"/>. With scale to zero (ADR 0004)
/// it only runs while the gateway is awake; the platform's reconciliation covers what it misses.
/// </summary>
internal sealed partial class WebhookWorker(
    IServiceScopeFactory scopes,
    IOptions<FakePixOptions> options,
    ILogger<WebhookWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Webhook.PollInterval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<WebhookDispatcher>().DeliverDueAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Delivering webhooks failed; trying again on the next tick")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
