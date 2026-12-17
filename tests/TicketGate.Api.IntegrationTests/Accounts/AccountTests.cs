using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Accounts;

public sealed class AccountTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private Browser NewBrowser() => new(Api.CreateClient());

    [Fact]
    public async Task Registering_creates_a_buyer_and_signs_them_in()
    {
        var browser = NewBrowser();

        var response = await browser.RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var registered = await ReadAsync<MeBody>(response);
        registered.Name.ShouldBe("Ana Souza");
        registered.Email.ShouldBe("ana@example.com");
        registered.Roles.ShouldBe(["Buyer"]);
        (await MeAsync(browser)).ShouldBe(registered, new MeComparer());
    }

    [Fact]
    public async Task The_session_cookie_is_http_only_secure_and_same_site_strict()
    {
        var response = await NewBrowser().RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var sessionCookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("TicketGate.Session=", StringComparison.Ordinal));
        sessionCookie.ShouldContain("httponly", Case.Insensitive);
        sessionCookie.ShouldContain("secure", Case.Insensitive);
        sessionCookie.ShouldContain("samesite=strict", Case.Insensitive);
    }

    [Theory]
    [InlineData("", "ana@example.com", "senha-segura", "Name")]
    [InlineData("Ana", "não-é-email", "senha-segura", "Email")]
    [InlineData("Ana", "ana@example.com", "curta12", "Password")]
    public async Task Registering_with_invalid_data_is_a_validation_problem(
        string name, string email, string password, string invalidField)
    {
        var response = await NewBrowser().RegisterAsync(name, email, password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await ReadAsync<ValidationProblemDetails>(response);
        problem.Errors.Keys.ShouldContain(invalidField);
    }

    [Fact]
    public async Task An_email_can_only_have_one_account()
    {
        await NewBrowser().RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var response = await NewBrowser().RegisterAsync("Outra Ana", "ANA@example.com", "outra-senha");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task Signing_in_with_the_right_password_starts_a_session()
    {
        await NewBrowser().RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");
        var browser = NewBrowser();

        var response = await browser.LoginAsync("ana@example.com", "senha-segura");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync<MeBody>(response)).Name.ShouldBe("Ana Souza");
        (await MeAsync(browser)).Email.ShouldBe("ana@example.com");
    }

    [Fact]
    public async Task A_wrong_password_is_refused_without_saying_which_part_was_wrong()
    {
        await NewBrowser().RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var wrongPassword = await NewBrowser().LoginAsync("ana@example.com", "senha-errada");
        var unknownEmail = await NewBrowser().LoginAsync("ninguem@example.com", "senha-segura");

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownEmail.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadAsync<ProblemDetails>(wrongPassword)).Title.ShouldBe((await ReadAsync<ProblemDetails>(unknownEmail)).Title);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_one()
    {
        await NewBrowser().RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");
        var browser = NewBrowser();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await browser.LoginAsync("ana@example.com", "senha-errada");
        }

        var response = await browser.LoginAsync("ana@example.com", "senha-segura");

        response.StatusCode.ShouldBe(HttpStatusCode.Locked);
        (await MeStatusAsync(browser)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var browser = NewBrowser();
        await browser.RegisterAsync("Ana Souza", "ana@example.com", "senha-segura");

        var response = await browser.LogoutAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await MeStatusAsync(browser)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_a_session_me_is_unauthorized()
    {
        var response = await NewBrowser().GetAsync("/api/me");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    private static async Task<MeBody> MeAsync(Browser browser)
    {
        var response = await browser.GetAsync("/api/me");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadAsync<MeBody>(response);
    }

    private static async Task<HttpStatusCode> MeStatusAsync(Browser browser) =>
        (await browser.GetAsync("/api/me")).StatusCode;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;

    /// <summary>Records holding lists compare the lists by reference; this compares them by content.</summary>
    private sealed class MeComparer : IEqualityComparer<MeBody>
    {
        public bool Equals(MeBody? x, MeBody? y) =>
            x is not null && y is not null && x.Id == y.Id && x.Name == y.Name && x.Email == y.Email
            && x.Roles.SequenceEqual(y.Roles);

        public int GetHashCode(MeBody obj) => obj.Id.GetHashCode();
    }
}
