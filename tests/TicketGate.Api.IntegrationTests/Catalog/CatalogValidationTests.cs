using System.Net;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Catalog;

/// <summary>Requests the API refuses before reaching the database, so no database is needed.</summary>
public sealed class CatalogValidationTests : IAsyncLifetime
{
    private readonly TicketGateApiFactory _api = new(UnreachableDatabase.ConnectionString);

    [Theory]
    [InlineData("/api/events?category=Opera")]
    [InlineData("/api/events?from=amanha")]
    public async Task Malformed_filters_are_a_validation_problem(string url)
    {
        var response = await _api.CreateClient().GetAsync(
            new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _api.DisposeAsync();
}
