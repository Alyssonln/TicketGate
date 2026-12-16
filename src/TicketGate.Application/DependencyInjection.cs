using Microsoft.Extensions.DependencyInjection;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Application.Health;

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

        return services;
    }
}
