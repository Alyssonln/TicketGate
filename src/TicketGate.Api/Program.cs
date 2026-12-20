using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Api.Orders;
using TicketGate.Api.Sweeps;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Tickets;
using TicketGate.Application;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Demo;
using TicketGate.Application.Emails;
using TicketGate.Application.Orders;
using TicketGate.Application.Refunds;
using TicketGate.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddInfrastructure();
builder.Services.AddApplication();
builder.Services.AddOptions<OrderOptions>().BindConfiguration(OrderOptions.Section);
builder.Services.AddOptions<RefundOptions>().BindConfiguration(RefundOptions.Section);
builder.Services.AddOptions<CancellationOptions>().BindConfiguration(CancellationOptions.Section);
builder.Services.AddOptions<CheckInOptions>().BindConfiguration(CheckInOptions.Section);
builder.Services.AddOptions<EmailOptions>().BindConfiguration(EmailOptions.Section);
builder.Services.AddOptions<DemoOptions>().BindConfiguration(DemoOptions.Section);
builder.Services.AddHostedService<ExpirySweepWorker>();
builder.Services.AddHostedService<RefundSweepWorker>();
builder.Services.AddHostedService<CancellationSweepWorker>();
builder.Services.AddHostedService<EmailDeliveryWorker>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();

// Identity's session cookie (ADR 0003): never readable by JavaScript, only sent to this origin.
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "TicketGate.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    // An API answers 401/403; it does not redirect to a login page (the SPA owns that).
    options.Events.OnRedirectToLogin = context => Reject(context.Response, StatusCodes.Status401Unauthorized);
    options.Events.OnRedirectToAccessDenied = context => Reject(context.Response, StatusCodes.Status403Forbidden);
});
builder.Services.AddAccountSessions();
if (builder.Configuration.GetValue<bool>("Sessions:KeysInDatabase"))
{
    builder.Services.KeepSessionKeysInDatabase();
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddAuthorization(Policies.Add);

// The SPA fetches a token from /api/antiforgery/token and sends it in a header on every mutation.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-XSRF-TOKEN";
    options.Cookie.Name = "TicketGate.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Real-time news of a Buyer's Orders (the checkout turns to "Pagamento confirmado" on its own).
builder.Services.AddSignalR().AddJsonProtocol(options => ConfigureJson(options.PayloadSerializerOptions));
builder.Services.AddSingleton<IOrderNotifier, SignalROrderNotifier>();

builder.Services.AddRateLimiter(options => RateLimits.Add(options, builder.Configuration));

builder.Services
    .AddControllers(options =>
    {
        options.Filters.Add(new ProducesJsonAttribute());
        // Every POST, PUT, PATCH and DELETE must carry the antiforgery token.
        options.Filters.Add<ValidateAntiforgeryOnMutations>();
    })
    .AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions));
// The OpenAPI generator reads these options (not MVC's) to describe the schemas.
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "TicketGate API";
        return Task.CompletedTask;
    });
    // Multi-line XML doc comments are joined with the OS's newline; the committed document must not
    // depend on whether it was built on Windows or Linux (CI checks it is up to date).
    options.AddOperationTransformer((operation, _, _) =>
    {
        operation.Summary = operation.Summary?.ReplaceLineEndings("\n");
        operation.Description = operation.Description?.ReplaceLineEndings("\n");
        return Task.CompletedTask;
    });
    options.AddSchemaTransformer((schema, _, _) =>
    {
        schema.Description = schema.Description?.ReplaceLineEndings("\n");
        return Task.CompletedTask;
    });
});

// Behind the hosting ingress (ADR 0004) the client's address arrives in X-Forwarded-For. Only the hop the
// ingress itself appended is trusted (ForwardLimit = 1), so a client cannot spoof its way past the rate limits.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapScalarApiReference("/docs");

// Same origin as the SPA (ADR 0003): in production the built SPA lives in wwwroot.
// Unknown /api routes stay a ProblemDetails 404; every other unknown route is a client-side route.
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHub<OrderHub>(OrderHub.Path);
app.MapDefaultEndpoints();

app.MapFallback("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("index.html");

app.Run();

// An API answers 401/403 instead of redirecting to a login page.
static Task Reject(HttpResponse response, int statusCode)
{
    response.StatusCode = statusCode;
    return Task.CompletedTask;
}

// Enums travel as names; numbers only as JSON numbers (the web default also reads them from strings,
// which makes the OpenAPI document describe every number as "integer | string").
static void ConfigureJson(JsonSerializerOptions options)
{
    options.Converters.Add(new JsonStringEnumConverter());
    options.NumberHandling = JsonNumberHandling.Strict;
}
