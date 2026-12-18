using Microsoft.EntityFrameworkCore;
using TicketGate.FakePixGateway;
using TicketGate.FakePixGateway.FakeBank;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Persistence;
using TicketGate.FakePixGateway.Refunds;
using TicketGate.FakePixGateway.Webhooks;

// The Fake Pix Gateway: imitates a Pix provider (a subset of BACEN's Pix API) for the platform, which talks to
// it only over HTTP. A separate process with its own database; deliberately simple, without layers.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDbContext<FakePixDbContext>(FakePixDbContext.ConnectionStringName);

builder.Services.AddOptions<FakePixOptions>()
    .BindConfiguration(FakePixOptions.Section)
    .ValidateDataAnnotations()
    .Validate(
        options => options.Webhook.Url is null || options.Webhook.Secret.Length > 0,
        "FakePix:Webhook:Secret is required to sign the webhooks sent to FakePix:Webhook:Url.")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);

// Webhooks to the platform: queued with each payment, delivered (and retried) by a background worker. Their HTTP
// client has no resilience handler: the dispatcher's own backoff is the retry policy.
builder.Services.AddScoped<WebhookDispatcher>();
builder.Services.AddHostedService<WebhookWorker>();
#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is experimental.
builder.Services.AddHttpClient(WebhookDispatcher.HttpClientName).RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
builder.Services.AddProblemDetails();

var app = builder.Build();

// Its own small schema: migrating at start-up keeps the gateway a single deployable.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FakePixDbContext>();
    await db.Database.CreateExecutionStrategy().ExecuteAsync(() => db.Database.MigrateAsync());
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiKeyFor("/cob");
app.UseApiKeyFor("/pix");

app.MapChargeApi();
app.MapRefundApi();
app.MapFakeBank();
app.MapDefaultEndpoints();

await app.RunAsync();

/// <summary>The gateway's entry point, visible to its tests' WebApplicationFactory.</summary>
public partial class Program;
