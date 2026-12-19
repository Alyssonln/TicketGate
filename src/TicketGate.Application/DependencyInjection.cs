using Microsoft.Extensions.DependencyInjection;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Admin;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Catalog;
using TicketGate.Application.Demo;
using TicketGate.Application.Emails;
using TicketGate.Application.Health;
using TicketGate.Application.Images;
using TicketGate.Application.Orders;
using TicketGate.Application.Payments;
using TicketGate.Application.Refunds;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IQueryHandler<GetSystemHealthQuery, SystemHealth>, GetSystemHealthHandler>();

        services.AddScoped<IQueryHandler<ListEventsQuery, IReadOnlyList<EventSummary>>, ListEventsHandler>();
        services.AddScoped<IQueryHandler<ListTrendingEventsQuery, IReadOnlyList<EventSummary>>, ListTrendingEventsHandler>();
        services.AddScoped<IQueryHandler<ListCatalogCitiesQuery, IReadOnlyList<string>>, ListCatalogCitiesHandler>();
        services.AddScoped<IQueryHandler<GetEventDetailsQuery, EventDetails?>, GetEventDetailsHandler>();

        services.AddScoped<ICommandHandler<RegisterBuyerCommand, Result<Account>>, RegisterBuyerHandler>();
        services.AddScoped<ICommandHandler<SignInCommand, Result<Account>>, SignInHandler>();
        services.AddScoped<ICommandHandler<SignOutCommand, Result>, SignOutHandler>();
        services.AddScoped<IQueryHandler<GetCurrentAccountQuery, Account?>, GetCurrentAccountHandler>();

        services.AddScoped<IQueryHandler<ListAllEventsQuery, IReadOnlyList<AdminEventListItem>>, ListAllEventsHandler>();
        services.AddScoped<IQueryHandler<GetAdminEventDetailsQuery, AdminEventDetails?>, GetAdminEventDetailsHandler>();
        services.AddScoped<IQueryHandler<GetEventHistoryQuery, IReadOnlyList<AuditEntryView>?>, GetEventHistoryHandler>();
        services.AddScoped<IQueryHandler<GetEventSalesQuery, EventSales?>, GetEventSalesHandler>();
        services.AddScoped<IQueryHandler<ListAdminOrdersQuery, IReadOnlyList<AdminOrderListItem>>, ListAdminOrdersHandler>();
        services.AddScoped<IQueryHandler<GetAdminOrderQuery, AdminOrderDetails?>, GetAdminOrderHandler>();
        services.AddScoped<IQueryHandler<SearchAdminTicketsQuery, IReadOnlyList<AdminTicketView>>, SearchAdminTicketsHandler>();
        services.AddScoped<ICommandHandler<CreateEventDraftCommand, Result<Guid>>, CreateEventDraftHandler>();
        services.AddScoped<ICommandHandler<EditEventDetailsCommand, Result>, EditEventDetailsHandler>();
        services.AddScoped<ICommandHandler<SetEventCoverCommand, Result>, SetEventCoverHandler>();
        services.AddScoped<ICommandHandler<PublishEventDraftCommand, Result>, PublishEventDraftHandler>();
        services.AddScoped<ICommandHandler<UnpublishEventToDraftCommand, Result>, UnpublishEventToDraftHandler>();

        services.AddScoped<IQueryHandler<GetImageQuery, StoredImage?>, GetImageHandler>();

        services.AddScoped<ICommandHandler<PlaceOrderCommand, Result<PlacedOrder>>, PlaceOrderHandler>();
        services.AddScoped<IQueryHandler<GetOrderQuery, OrderDetails?>, GetOrderHandler>();
        services.AddScoped<ICommandHandler<CancelOrderCommand, Result<OrderDetails>>, CancelOrderHandler>();

        services.AddScoped<DomainEventDispatcher>();
        services.AddScoped<RefundRequests>();
        services.AddScoped<PixPayments>();
        services.AddScoped<OverdueOrderSettlement>();
        services.AddScoped<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>, ExpireOverdueOrdersHandler>();
        services.AddScoped<ICommandHandler<SettleRefundsCommand, RefundSweepResult>, SettleRefundsHandler>();
        services.AddScoped<ICommandHandler<ReceivePixWebhookCommand, Result>, ReceivePixWebhookHandler>();
        services.AddScoped<IDomainEventHandler<OrderPaid>, IssueTicketsWhenOrderPaid>();

        services.AddScoped<BuyerEmails>();
        // The e-mail handlers, also by their own type: the demo queues a history's e-mails through them.
        services.AddEmailHandler<OrderPlaced, EmailWhenOrderPlaced>();
        services.AddEmailHandler<OrderPaid, EmailWhenOrderPaid>();
        services.AddEmailHandler<OrderExpired, EmailWhenOrderExpired>();
        services.AddEmailHandler<RefundCompleted, EmailWhenRefundCompleted>();
        services.AddEmailHandler<CancellationRequestDecided, EmailWhenCancellationDecided>();

        services.AddScoped<DemoEmails>();
        services.AddScoped<IQueryHandler<GetDemoSettingsQuery, DemoSettings>, GetDemoSettingsHandler>();
        services.AddScoped<ICommandHandler<StartDemoVisitorCommand, Result<Account>>, StartDemoVisitorHandler>();
        services.AddScoped<ICommandHandler<SignInAsDemoAdministratorCommand, Result<Account>>, SignInAsDemoAdministratorHandler>();
        services.AddScoped<IQueryHandler<ListDemoInboxQuery, Result<DemoEmail[]>>, ListDemoInboxHandler>();
        services.AddScoped<ICommandHandler<SendPendingEmailsCommand, EmailDeliveryResult>, SendPendingEmailsHandler>();
        services.AddScoped<TicketViews>();
        services.AddScoped<IQueryHandler<ListMyTicketsQuery, IReadOnlyList<TicketView>>, ListMyTicketsHandler>();
        services.AddScoped<ICommandHandler<SetTicketHolderCommand, Result<TicketView>>, SetTicketHolderHandler>();
        services.AddScoped<ICommandHandler<RegenerateTicketQrCommand, Result<TicketView>>, RegenerateTicketQrHandler>();
        services.AddScoped<ICommandHandler<CheckInTicketCommand, Result<CheckInResult>>, CheckInTicketHandler>();

        services.AddScoped<TicketCancellation>();
        services.AddScoped<CancellationRefusals>();
        services.AddScoped<ICommandHandler<RequestTicketCancellationCommand, Result<TicketView>>, RequestTicketCancellationHandler>();
        services.AddScoped<IQueryHandler<ListPendingCancellationsQuery, IReadOnlyList<PendingCancellation>>, ListPendingCancellationsHandler>();
        services.AddScoped<ICommandHandler<ApproveCancellationCommand, Result>, ApproveCancellationHandler>();
        services.AddScoped<ICommandHandler<RefuseCancellationCommand, Result>, RefuseCancellationHandler>();
        services.AddScoped<ICommandHandler<CancelTicketCommand, Result>, CancelTicketHandler>();
        services.AddScoped<ICommandHandler<RefuseStartedCancellationRequestsCommand, int>, RefuseStartedCancellationRequestsHandler>();

        return services;
    }

    private static void AddEmailHandler<TEvent, THandler>(this IServiceCollection services)
        where TEvent : TicketGate.Domain.IDomainEvent
        where THandler : class, IDomainEventHandler<TEvent>
    {
        services.AddScoped<THandler>();
        services.AddScoped<IDomainEventHandler<TEvent>>(provider => provider.GetRequiredService<THandler>());
    }
}
