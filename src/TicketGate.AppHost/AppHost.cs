using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// LoadTest=true (tests/load/README.md): the same stack, on a database that dies with the run and without the
// sign-up limit per address, since every virtual Buyer comes from the same one.
var loadTest = builder.Configuration.GetValue<bool>("LoadTest");

var postgres = builder.AddPostgres("postgres");
if (!loadTest)
{
    postgres.WithDataVolume().WithLifetime(ContainerLifetime.Persistent);
}

var database = postgres.AddDatabase("ticketgate");

// The Fake Pix Gateway is another app with its own database; the platform reaches it only over HTTP,
// with this API key. Override it with `dotnet user-secrets set Parameters:fakepix-api-key <value>`.
var fakePixDatabase = postgres.AddDatabase("fakepix");
var fakePixApiKey = builder.AddParameter("fakepix-api-key", "dev-fakepix-key", secret: true);
// Signs the gateway's webhooks to the platform (HMAC-SHA256); both sides hold it.
var pixWebhookSecret = builder.AddParameter("pix-webhook-secret", "dev-pix-webhook-secret", secret: true);
// The Tickets' QR tokens are derived from it; the database keeps only their hashes. Never change it once in use.
var ticketTokenKey = builder.AddParameter("ticket-token-key", "dev-ticket-token-key", secret: true);

// DemoMode: on in development, which runs the demo. Turn it off with
// `dotnet user-secrets set Parameters:demo-mode false` in this project.
var demoMode = builder.AddParameter("demo-mode", "true");

var fakePixGateway = builder.AddDotnetProject("fakepix-gateway", "../TicketGate.FakePixGateway/TicketGate.FakePixGateway.csproj")
    .WithPooledReference(fakePixDatabase)
    .WithEnvironment("FakePix__ApiKey", fakePixApiKey)
    .WithEnvironment("FakePix__Webhook__Secret", pixWebhookSecret)
    // The demo turns on the Fake Bank's chaos mode (duplicated, out-of-order, late webhooks; Pix after expiry).
    .WithEnvironment("FakePix__DemoMode", demoMode)
    .WaitFor(fakePixDatabase)
    .WithHttpHealthCheck("/health")
    // The Fake Bank page opens in the Buyer's browser.
    .WithExternalHttpEndpoints();

// The development Administrator (the only way one exists is this seed). Override the password with
// `dotnet user-secrets set Parameters:admin-password <value>` in this project.
var adminPassword = builder.AddParameter("admin-password", "admin-ticketgate", secret: true);

var migrations = builder.AddDotnetProject("migrations", "../TicketGate.MigrationService/TicketGate.MigrationService.csproj")
    .WithReference(database)
    .WithEnvironment("Seed__Demo", "true")
    .WithEnvironment("Seed__Admin__Email", "admin@ticketgate.local")
    .WithEnvironment("Seed__Admin__Password", adminPassword)
    // The demo's Tickets get their QR tokens from the same key as the API's (an Administrator can scan them).
    .WithEnvironment("Tickets__TokenKey", ticketTokenKey)
    .WaitFor(database);

// Mailpit catches every e-mail the API sends in development; its inbox opens from the dashboard (endpoint "http").
var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.28")
    .WithHttpEndpoint(targetPort: 8025, name: "http")
    .WithEndpoint(targetPort: 1025, name: "smtp", scheme: "tcp");
var smtp = mailpit.GetEndpoint("smtp");

var api = builder.AddDotnetProject("api", "../TicketGate.Api/TicketGate.Api.csproj")
    .WithPooledReference(database)
    // The Pix provider: found by service discovery, authenticated with the shared API key.
    .WithReference(fakePixGateway)
    .WithEnvironment("PixGateway__BaseUrl", "https+http://fakepix-gateway")
    .WithEnvironment("PixGateway__ApiKey", fakePixApiKey)
    .WithEnvironment("PixGateway__WebhookSecret", pixWebhookSecret)
    .WithEnvironment("Tickets__TokenKey", ticketTokenKey)
    // DemoMode: one-click entries, the in-app inbox, the "Simular pagamento" button pointing at the Fake Bank.
    .WithEnvironment("Demo__Enabled", demoMode)
    .WithEnvironment("Demo__FakeBankUrl", fakePixGateway.GetEndpoint("http"))
    .WithEnvironment("Demo__AdminEmail", "admin@ticketgate.local")
    // The e-mail outbox is delivered (on in Development) to Mailpit over SMTP (MailKit).
    .WithEnvironment("Emails__Smtp__Host", smtp.Property(EndpointProperty.Host))
    .WithEnvironment("Emails__Smtp__Port", smtp.Property(EndpointProperty.Port))
    .WaitFor(mailpit)
    .WaitForCompletion(migrations)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints();

if (loadTest)
{
    api.WithEnvironment("RateLimiting__Account__PermitLimit", "1000000");
}

// The gateway calls the platform back: its webhook lands on the API's /api/webhooks/pix.
fakePixGateway.WithEnvironment(
    "FakePix__Webhook__Url", ReferenceExpression.Create($"{api.GetEndpoint("http")}/api/webhooks/pix"));

// In dev the Vite server proxies /api to the API, so the browser sees one origin (ADR 0003).
var web = builder.AddViteApp("web", "../web")
    .WithPnpm()
    .WithReference(api)
    .WaitFor(api);

// The links in the e-mails ("Meus ingressos", the checkout) go to the SPA.
api.WithEnvironment("Emails__AppUrl", web.GetEndpoint("http"));

// In production the API itself serves the built SPA from wwwroot: one origin there too.
api.PublishWithContainerFiles(web, "wwwroot");

builder.Build().Run();

internal static class DatabaseReferences
{
    /// <summary>
    /// A reference to <paramref name="database"/> with a bounded connection pool. The platform and the gateway share one
    /// PostgreSQL, which takes 100 connections, and Npgsql's default pool is 100 for each: in a spike (tests/load) they
    /// ran out of them. With 40 each, a request waits its turn (up to a minute) instead.
    /// </summary>
    public static IResourceBuilder<T> WithPooledReference<T>(
        this IResourceBuilder<T> app, IResourceBuilder<PostgresDatabaseResource> database)
        where T : IResourceWithEnvironment =>
        app.WithReference(database).WithEnvironment(
            $"ConnectionStrings__{database.Resource.Name}",
            ReferenceExpression.Create($"{database.Resource.ConnectionStringExpression};Maximum Pool Size=40;Timeout=60"));
}
