using System.Net;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>Only an Administrator creates, edits, uploads covers for or publishes Events.</summary>
public sealed class AdminEventAuthorizationTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    public static TheoryData<string> Actions => ["create", "read", "history", "update", "cover", "publish", "unpublish"];

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task A_buyer_is_forbidden(string action)
    {
        var eventId = await CreateDraftAsAdminAsync();
        var buyer = new Browser(Api.CreateClient());
        await buyer.RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var response = await SendAsync(buyer, action, eventId);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await AdminArrangement.HistoryAsync(await new AdminArrangement(Api).SignInAsAdminAsync(), eventId))
            .ShouldHaveSingleItem().Action.ShouldBe("EventCreated");
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public async Task Without_a_session_it_is_unauthorized(string action)
    {
        var eventId = await CreateDraftAsAdminAsync();

        var response = await SendAsync(new Browser(Api.CreateClient()), action, eventId);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<Guid> CreateDraftAsAdminAsync() =>
        await AdminArrangement.CreateAsync(await new AdminArrangement(Api).SignInAsAdminAsync(), AdminArrangement.ValidForm());

    private static Task<HttpResponseMessage> SendAsync(Browser browser, string action, Guid eventId) => action switch
    {
        "create" => browser.PostAsync("/api/admin/events", AdminArrangement.ValidForm()),
        "read" => browser.GetAsync($"/api/admin/events/{eventId}"),
        "history" => browser.GetAsync($"/api/admin/events/{eventId}/history"),
        "update" => browser.PutAsync($"/api/admin/events/{eventId}", AdminArrangement.ValidForm()),
        "cover" => AdminArrangement.UploadCoverAsync(browser, eventId, AdminArrangement.Png()),
        "publish" => browser.PostAsync($"/api/admin/events/{eventId}/publish"),
        "unpublish" => browser.PostAsync($"/api/admin/events/{eventId}/unpublish"),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };
}
