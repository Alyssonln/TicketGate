using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Admin;
using TicketGate.Application.Auditing;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Catalog;
using TicketGate.Application.Health;
using TicketGate.Application.Images;
using TicketGate.Application.Orders;
using TicketGate.Application.Payments;
using TicketGate.Infrastructure.Admin;
using TicketGate.Infrastructure.Auditing;
using TicketGate.Infrastructure.Cancellations;
using TicketGate.Infrastructure.Catalog;
using TicketGate.Application.Demo;
using TicketGate.Application.Emails;
using TicketGate.Infrastructure.Demo;
using TicketGate.Infrastructure.Emails;
using TicketGate.Infrastructure.Health;
using TicketGate.Infrastructure.Identity;
using TicketGate.Infrastructure.Images;
using TicketGate.Infrastructure.Orders;
using TicketGate.Infrastructure.Payments;
using TicketGate.Infrastructure.Persistence;
using TicketGate.Application.Refunds;
using TicketGate.Infrastructure.Refunds;
using TicketGate.Infrastructure.Tickets;
using TicketGate.Application.Tickets;

namespace TicketGate.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence (PostgreSQL via EF Core, with Aspire's retries, health check and telemetry),
    /// the account stores, and the adapters behind the Application's ports.
    /// </summary>
    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<TicketGateDbContext>(TicketGateDbContext.ConnectionStringName);

        builder.Services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                // Only a length rule (at least 8); no e-mail confirmation (issue #12).
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<TicketGateDbContext>();

        builder.Services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();
        builder.Services.AddScoped<IEventRepository, EventRepository>();
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddScoped<IAuditLog, AuditLog>();
        builder.Services.AddScoped<IAdminSalesReader, AdminSalesReader>();
        builder.Services.AddScoped<IImageStorage, PostgresImageStorage>();
        builder.Services.AddScoped<IOrderRepository, OrderRepository>();
        builder.Services.AddScoped<ITicketRepository, TicketRepository>();
        builder.Services.AddScoped<IRefundRepository, RefundRepository>();
        builder.Services.AddScoped<ICancellationRepository, CancellationRepository>();
        builder.Services.AddScoped<IPixNotificationLog, PixNotificationLog>();
        builder.Services.AddScoped<IPixWebhookReader, HmacPixWebhookReader>();
        builder.Services.AddOptions<TicketOptions>().BindConfiguration(TicketOptions.Section);
        builder.Services.AddSingleton<ITicketTokens, HmacTicketTokens>();

        builder.Services.AddScoped<IEmailOutbox, EmailOutbox>();
        builder.Services.AddScoped<IDemoStore, DemoStore>();
        builder.Services.AddSingleton<IEmailRenderer, RazorEmailRenderer>();
        builder.Services.AddOptions<SmtpOptions>().BindConfiguration(SmtpOptions.Section);
        builder.Services.AddSingleton<IEmailSender, MailKitEmailSender>();

        // The Pix provider over HTTP. With Aspire, BaseUrl is the service name and service discovery resolves it.
        builder.Services.AddOptions<PixGatewayOptions>().BindConfiguration(PixGatewayOptions.Section);
        builder.Services.AddHttpClient<IPixGateway, HttpPixGateway>((services, client) =>
        {
            var baseUrl = services.GetRequiredService<IOptions<PixGatewayOptions>>().Value.BaseUrl;
            if (baseUrl is not null)
            {
                client.BaseAddress = baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");
            }
        });

        return builder;
    }

    /// <summary>
    /// Signing in and out with Identity's cookie: only for a web host, which also sets up the cookie
    /// authentication itself (the migration service has no HTTP context).
    /// </summary>
    public static IServiceCollection AddAccountSessions(this IServiceCollection services)
    {
        services.AddIdentityCore<ApplicationUser>().AddSignInManager();
        services.AddScoped<IAccountService, IdentityAccountService>();
        return services;
    }

    /// <summary>
    /// Keeps the keys that protect the session and antiforgery cookies in the database. For a host whose disk does not
    /// outlive it (scale to zero, ADR 0004): otherwise every start would sign everyone out.
    /// </summary>
    public static IServiceCollection KeepSessionKeysInDatabase(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName("TicketGate").PersistKeysToDbContext<TicketGateDbContext>();
        return services;
    }
}
