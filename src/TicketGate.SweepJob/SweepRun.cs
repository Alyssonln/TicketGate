using TicketGate.Application;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Emails;
using TicketGate.Application.Orders;
using TicketGate.Application.Refunds;
using TicketGate.Infrastructure;

namespace TicketGate.SweepJob;

public static class SweepJobRegistration
{
    /// <summary>The platform's use cases without a web host: nobody is signed in and no page is listening.</summary>
    public static IHostApplicationBuilder AddSweepJob(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddInfrastructure();
        builder.Services.AddApplication();
        builder.Services.AddOptions<OrderOptions>().BindConfiguration(OrderOptions.Section);
        builder.Services.AddOptions<RefundOptions>().BindConfiguration(RefundOptions.Section);
        builder.Services.AddOptions<CancellationOptions>().BindConfiguration(CancellationOptions.Section);
        builder.Services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section);
        // The e-mails about what is settled look the Buyer up through the account service, sign-in parts included.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAuthentication();
        builder.Services.AddAccountSessions();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ICurrentUser, Nobody>();
        builder.Services.AddSingleton<IOrderNotifier, NoOpenPages>();
        builder.Services.AddSingleton<SweepRun>();
        return builder;
    }

    private sealed class Nobody : ICurrentUser
    {
        public Guid? Id => null;

        public bool IsInRole(string role) => false;
    }

    /// <summary>The real-time hub lives in the API; a checkout left open learns of it from its own polling.</summary>
    private sealed class NoOpenPages : IOrderNotifier
    {
        public Task OrderChangedAsync(Guid buyerId, Guid orderId, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>
/// Every sweep, once: what a scheduled Container Apps Job runs in production, where the API scales to zero
/// (ADR 0004). In development the API's own background workers run the same use cases.
/// </summary>
public sealed partial class SweepRun(IServiceScopeFactory scopes, ILogger<SweepRun> logger)
{
    /// <summary>Runs them all, even after one fails; false when any did.</summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var expiry = await TryAsync<ExpireOverdueOrdersCommand, ExpirySweepResult>("expiry sweep", new(), cancellationToken);
        var refunds = await TryAsync<SettleRefundsCommand, RefundSweepResult>("refund sweep", new(), cancellationToken);
        var cancellations = await TryAsync<RefuseStartedCancellationRequestsCommand, int>("cancellation sweep", new(), cancellationToken);
        return expiry && refunds && cancellations;
    }

    private async Task<bool> TryAsync<TCommand, TResult>(string sweep, TCommand command, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<TCommand, TResult>>()
                .HandleAsync(command, cancellationToken);
            var outcome = result?.ToString();
            LogSwept(logger, sweep, outcome);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception, sweep);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The {Sweep} ran: {Result}")]
    private static partial void LogSwept(ILogger logger, string sweep, string? result);

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Sweep} failed; the next run tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception, string sweep);
}
