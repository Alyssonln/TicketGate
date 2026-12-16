using Microsoft.Extensions.DependencyInjection;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Health;

namespace TicketGate.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IQueryHandler<GetSystemHealthQuery, SystemHealth>, GetSystemHealthHandler>();
        return services;
    }
}
