var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

var database = postgres.AddDatabase("ticketgate");

var migrations = builder.AddDotnetProject("migrations", "../TicketGate.MigrationService/TicketGate.MigrationService.csproj")
    .WithReference(database)
    .WithEnvironment("Seed__Demo", "true")
    .WaitFor(database);

var api = builder.AddDotnetProject("api", "../TicketGate.Api/TicketGate.Api.csproj")
    .WithReference(database)
    .WaitForCompletion(migrations)
    .WithHttpHealthCheck("/health")
    .WithExternalHttpEndpoints();

// In dev the Vite server proxies /api to the API, so the browser sees one origin (ADR 0003).
var web = builder.AddViteApp("web", "../web")
    .WithPnpm()
    .WithReference(api)
    .WaitFor(api);

// In production the API itself serves the built SPA from wwwroot: one origin there too.
api.PublishWithContainerFiles(web, "wwwroot");

builder.Build().Run();
