using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;
using TicketGate.Api.Http;
using TicketGate.Application;
using TicketGate.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddInfrastructure();
builder.Services.AddApplication();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();

builder.Services
    .AddControllers(options => options.Filters.Add(new ProducesJsonAttribute()))
    .AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions));
// The OpenAPI generator reads these options (not MVC's) to describe the schemas.
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));

builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "TicketGate API";
    return Task.CompletedTask;
}));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapScalarApiReference("/docs");

// Same origin as the SPA (ADR 0003): in production the built SPA lives in wwwroot.
// Unknown /api routes stay a ProblemDetails 404; every other unknown route is a client-side route.
app.UseStaticFiles();

app.MapControllers();
app.MapDefaultEndpoints();

app.MapFallback("/api/{**path}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("index.html");

app.Run();

// Enums travel as names; numbers only as JSON numbers (the web default also reads them from strings,
// which makes the OpenAPI document describe every number as "integer | string").
static void ConfigureJson(JsonSerializerOptions options)
{
    options.Converters.Add(new JsonStringEnumConverter());
    options.NumberHandling = JsonNumberHandling.Strict;
}
