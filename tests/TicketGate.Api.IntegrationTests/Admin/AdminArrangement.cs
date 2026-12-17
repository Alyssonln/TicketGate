using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Infrastructure.Identity;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>Signs in as the seeded Administrator and drives the Admin API like the panel does.</summary>
internal sealed class AdminArrangement(TicketGateApiFactory api)
{
    public const string AdminEmail = "admin@ticketgate.test";
    public const string AdminPassword = "senha-do-admin";

    /// <summary>The first bytes of every PNG file: enough for the API to recognise one.</summary>
    public static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] Png(int size = 64) => [.. PngSignature, .. new byte[size - PngSignature.Length]];

    /// <summary>A complete, valid form: Saturday 20 March 2027, 21:00 to 23:00 in São Paulo, one Ticket Type.</summary>
    public static EventFormBody ValidForm() => new(
        "Festival Aurora",
        "Line-up:\nAna Vitória",
        "Shows",
        "Arena Pacaembu",
        "São Paulo",
        "SP",
        "America/Sao_Paulo",
        new DateTime(2027, 3, 20, 21, 0, 0),
        new DateTime(2027, 3, 20, 23, 0, 0),
        SalesStartAt: null,
        SalesEndAt: null,
        PurchaseLimit: null,
        [new TicketTypeFormBody(null, "Pista", 180m, 100)]);

    public async Task<Browser> SignInAsAdminAsync()
    {
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await AccountSeeder.SeedAdminAsync(
                scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                api.Clock,
                "Administradora Bia",
                AdminEmail,
                AdminPassword,
                TestContext.Current.CancellationToken);
        }

        var browser = new Browser(api.CreateClient());
        (await browser.LoginAsync(AdminEmail, AdminPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return browser;
    }

    public static async Task<Guid> CreateAsync(Browser admin, EventFormBody form)
    {
        var response = await admin.PostAsync("/api/admin/events", form);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<CreatedEventBody>(TestContext.Current.CancellationToken))!.Id;
    }

    public static Task<HttpResponseMessage> UploadCoverAsync(
        Browser admin, Guid eventId, byte[] bytes, string contentType = "image/png", string fileName = "capa.png") =>
        admin.PutFileAsync($"/api/admin/events/{eventId}/cover", "file", fileName, contentType, bytes);

    public static async Task<AdminEventBody> GetAsync(Browser admin, Guid eventId) =>
        (await admin.Client.GetFromJsonAsync<AdminEventBody>(
            new Uri($"/api/admin/events/{eventId}", UriKind.Relative), TestContext.Current.CancellationToken))!;

    public static async Task<IReadOnlyList<AuditEntryBody>> HistoryAsync(Browser admin, Guid eventId) =>
        (await admin.Client.GetFromJsonAsync<IReadOnlyList<AuditEntryBody>>(
            new Uri($"/api/admin/events/{eventId}/history", UriKind.Relative), TestContext.Current.CancellationToken))!;
}
