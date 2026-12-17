using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Infrastructure.Identity;

namespace TicketGate.Api.IntegrationTests.Accounts;

public sealed class RoleAuthorizationTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private const string AdminArea = "/api/admin/events";

    [Fact]
    public async Task The_seeded_admin_reaches_the_admin_area()
    {
        await SeedAdminAsync("admin@ticketgate.test", "senha-do-admin");
        var browser = new Browser(Api.CreateClient());
        var login = await browser.LoginAsync("admin@ticketgate.test", "senha-do-admin");

        var response = await browser.GetAsync(AdminArea);

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await browser.GetAsync("/api/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Seeding_the_admin_twice_keeps_one_account()
    {
        await SeedAdminAsync("admin@ticketgate.test", "senha-do-admin");
        await SeedAdminAsync("admin@ticketgate.test", "senha-do-admin");

        await using var scope = Api.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        (await users.GetUsersInRoleAsync("Admin")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_buyer_is_forbidden_from_the_admin_area()
    {
        var browser = new Browser(Api.CreateClient());
        await browser.RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var response = await browser.GetAsync(AdminArea);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Without_a_session_the_admin_area_is_unauthorized_not_a_redirect()
    {
        var response = await new Browser(Api.CreateClient()).GetAsync(AdminArea);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task SeedAdminAsync(string email, string password)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await AccountSeeder.SeedAdminAsync(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            Api.Clock,
            "Administrador",
            email,
            password,
            TestContext.Current.CancellationToken);
    }
}
