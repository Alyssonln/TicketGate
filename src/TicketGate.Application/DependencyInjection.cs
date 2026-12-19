using Microsoft.Extensions.DependencyInjection;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Admin;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Catalog;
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
        services.AddScoped<IDomainEventHandler<OrderPlaced>, EmailWhenOrderPlaced>();
        services.AddScoped<IDomainEventHandler<OrderPaid>, EmailWhenOrderPaid>();
        services.AddScoped<IDomainEventHandler<OrderExpired>, EmailWhenOrderExpired>();
        services.AddScoped<IDomainEventHandler<RefundCompleted>, EmailWhenRefundCompleted>();
        services.AddScoped<IDomainEventHandler<CancellationRequestDecided>, EmailWhenCancellationDecided>();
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
}
