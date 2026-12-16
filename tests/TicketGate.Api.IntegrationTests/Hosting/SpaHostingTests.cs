using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Hosting;

/// <summary>
/// In production the API serves the built SPA from its web root, so both share one origin
/// (required by cookie auth, ADR 0003). These tests need no database.
/// </summary>
public sealed class SpaHostingTests : IAsyncLifetime
{
    private const string SpaIndex = "<!doctype html><title>TicketGate SPA</title>";

    private readonly string _webRoot = Directory.CreateTempSubdirectory("ticketgate-webroot-").FullName;
    private readonly TicketGateApiFactory _api;

    public SpaHostingTests()
    {
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), SpaIndex);
        _api = new TicketGateApiFactory(UnreachableDatabase.ConnectionString) { WebRoot = _webRoot };
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/eventos/show-de-rock")]
    public async Task Client_side_routes_are_answered_with_the_spa(string path)
    {
        var response = await _api.CreateClient().GetAsync(
            new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(SpaIndex);
    }

    [Fact]
    public async Task Unknown_api_routes_are_a_problem_details_404_not_the_spa()
    {
        var response = await _api.CreateClient().GetAsync(
            new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Status.ShouldBe(404);
    }

    [Fact]
    public async Task The_openapi_document_and_the_scalar_reference_are_published()
    {
        var client = _api.CreateClient();

        var document = await client.GetStringAsync(
            new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        document.ShouldContain("\"/api/health\"");

        var docs = await client.GetAsync(new Uri("/docs", UriKind.Relative), TestContext.Current.CancellationToken);
        docs.StatusCode.ShouldBe(HttpStatusCode.OK);
        docs.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _api.DisposeAsync();
        Directory.Delete(_webRoot, recursive: true);
    }
}
