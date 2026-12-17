using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Accounts;

/// <summary>Malformed sign-ups and sign-ins are refused before any database work, so no database is needed.</summary>
public sealed class AccountValidationTests : IAsyncLifetime
{
    private readonly TicketGateApiFactory _api = new(UnreachableDatabase.ConnectionString);

    [Theory]
    [InlineData("", "ana@example.com", "senha-segura", "Name")]
    [InlineData("Ana", "não-é-email", "senha-segura", "Email")]
    [InlineData("Ana", "ana@example.com", "curta12", "Password")]
    public async Task A_malformed_sign_up_is_a_validation_problem(
        string name, string email, string password, string invalidField)
    {
        var response = await new Browser(_api.CreateClient()).RegisterAsync(name, email, password);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Errors.Keys.ShouldContain(invalidField);
    }

    [Fact]
    public async Task A_sign_in_without_a_password_is_a_validation_problem()
    {
        var response = await new Browser(_api.CreateClient()).LoginAsync("ana@example.com", "");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _api.DisposeAsync();
}
