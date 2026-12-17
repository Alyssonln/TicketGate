using Microsoft.EntityFrameworkCore;
using TicketGate.FakePixGateway;
using TicketGate.FakePixGateway.FakeBank;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Persistence;

// The Fake Pix Gateway: imitates a Pix provider (a subset of BACEN's Pix API) for the platform, which talks to
// it only over HTTP. A separate process with its own database; deliberately simple, without layers.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDbContext<FakePixDbContext>(FakePixDbContext.ConnectionStringName);

builder.Services.AddOptions<FakePixOptions>()
    .BindConfiguration(FakePixOptions.Section)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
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

app.MapChargeApi();
app.MapFakeBank();
app.MapDefaultEndpoints();

await app.RunAsync();

/// <summary>The gateway's entry point, visible to its tests' WebApplicationFactory.</summary>
public partial class Program;
