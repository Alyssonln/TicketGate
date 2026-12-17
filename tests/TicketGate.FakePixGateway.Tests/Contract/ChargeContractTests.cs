using System.Net;
using System.Net.Http.Json;
using TicketGate.FakePixGateway.Tests.Infrastructure;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>The platform's side of the gateway: create, read and remove Charges (BACEN's "cob").</summary>
public sealed class ChargeContractTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    public const string Txid = "0193f7a1b2c37d4e8f9a0b1c2d3e4f50";

    private static readonly CreateChargeBody AFifteenMinuteCharge =
        new(new CalendarBody(900), new AmountBody("37.00"), "Pedido TG-7K3Q9X");

    [Fact]
    public async Task A_new_charge_is_active_with_a_br_code_pointing_at_its_location()
    {
        var response = await Gateway.CreatePlatformClient().PutAsJsonAsync(
            Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var charge = await ReadAsync(response);
        charge.Txid.ShouldBe(Txid);
        charge.Status.ShouldBe("ATIVA");
        charge.Revisao.ShouldBe(0);
        charge.Calendario.ShouldBe(new CalendarBody(900, GatewayFactory.InitialTime));
        charge.Valor.ShouldBe(new AmountBody("37.00"));
        charge.SolicitacaoPagador.ShouldBe("Pedido TG-7K3Q9X");
        charge.Loc.TipoCob.ShouldBe("cob");
        charge.Loc.Location.ShouldBe(charge.Location);
        charge.Chave.ShouldNotBeNullOrWhiteSpace();
        charge.Pix.ShouldBeNull();

        BrCodeReader.HasValidCrc(charge.PixCopiaECola).ShouldBeTrue();
        var brCode = BrCodeReader.Parse(charge.PixCopiaECola);
        brCode["01"].ShouldBe("12");
        brCode["26.00"].ShouldBe("br.gov.bcb.pix");
        brCode["26.25"].ShouldBe(charge.Location);
        brCode["59"].ShouldBe("TICKETGATE DEMO");
        brCode["62.05"].ShouldBe("***");
    }

    [Fact]
    public async Task Creating_the_same_charge_again_returns_the_first_one()
    {
        var client = Gateway.CreatePlatformClient();
        var first = await ReadAsync(await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken));
        Gateway.Clock.Advance(TimeSpan.FromMinutes(1));

        var retry = await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);

        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(retry)).ShouldBeEquivalentTo(first);
    }

    [Fact]
    public async Task Reusing_a_txid_for_a_different_charge_is_a_conflict()
    {
        var client = Gateway.CreatePlatformClient();
        await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);

        var other = await client.PutAsJsonAsync(
            Url(Txid), AFifteenMinuteCharge with { Valor = new AmountBody("38.00") }, TestContext.Current.CancellationToken);

        other.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetAsync(Txid)).Valor.Original.ShouldBe("37.00");
    }

    [Theory]
    [InlineData("curto123", 900, "37.00")]
    [InlineData("0193f7a1-b2c3-7d4e-8f9a-0b1c2d3e4f50", 900, "37.00")]
    [InlineData(Txid, 0, "37.00")]
    [InlineData(Txid, 900, "37")]
    [InlineData(Txid, 900, "0.00")]
    [InlineData(Txid, 900, "37,00")]
    public async Task A_malformed_charge_is_refused(string txid, int expiration, string amount)
    {
        var response = await Gateway.CreatePlatformClient().PutAsJsonAsync(
            Url(txid), new CreateChargeBody(new CalendarBody(expiration), new AmountBody(amount)),
            TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [Fact]
    public async Task A_charge_reads_back_as_created()
    {
        var created = await ReadAsync(await Gateway.CreatePlatformClient().PutAsJsonAsync(
            Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken));

        (await GetAsync(Txid)).ShouldBeEquivalentTo(created);
    }

    [Fact]
    public async Task An_unknown_charge_is_not_found()
    {
        var response = await Gateway.CreatePlatformClient().GetAsync(
            new Uri(Url(Txid), UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_expired_charge_stays_active_as_in_the_central_bank_api()
    {
        await Gateway.CreatePlatformClient().PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);
        Gateway.Clock.Advance(TimeSpan.FromMinutes(16));

        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task The_platform_can_remove_an_active_charge_once()
    {
        var client = Gateway.CreatePlatformClient();
        await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);

        var removal = await client.PatchAsJsonAsync(
            Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"), TestContext.Current.CancellationToken);
        var again = await client.PatchAsJsonAsync(
            Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"), TestContext.Current.CancellationToken);

        removal.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(removal)).Status.ShouldBe("REMOVIDA_PELO_USUARIO_RECEBEDOR");
        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("CONCLUIDA")]
    [InlineData("REMOVIDA_PELO_PSP")]
    public async Task The_platform_can_only_ask_for_removal(string status)
    {
        var client = Gateway.CreatePlatformClient();
        await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);

        var change = await client.PatchAsJsonAsync(Url(Txid), new RemoveChargeBody(status), TestContext.Current.CancellationToken);

        change.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task Removing_an_unknown_charge_is_not_found()
    {
        var response = await Gateway.CreatePlatformClient().PatchAsJsonAsync(
            Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outra-chave")]
    public async Task Without_the_api_key_the_charge_api_is_unauthorized(string? apiKey)
    {
        var client = Gateway.CreateClient();
        if (apiKey is not null)
        {
            client.DefaultRequestHeaders.Add(ApiKeyMiddleware.Header, apiKey);
        }

        var create = await client.PutAsJsonAsync(Url(Txid), AFifteenMinuteCharge, TestContext.Current.CancellationToken);
        var read = await client.GetAsync(new Uri(Url(Txid), UriKind.Relative), TestContext.Current.CancellationToken);
        var remove = await client.PatchAsJsonAsync(
            Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"), TestContext.Current.CancellationToken);

        create.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        remove.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_the_api_key_even_a_malformed_request_is_unauthorized()
    {
        using var body = new StringContent("{ isto não é json", System.Text.Encoding.UTF8, "application/json");

        var response = await Gateway.CreateClient().PutAsync(
            new Uri(Url(Txid), UriKind.Relative), body, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    public static string Url(string txid) => $"/cob/{txid}";

    private async Task<ChargeBody> GetAsync(string txid) =>
        (await Gateway.CreatePlatformClient().GetFromJsonAsync<ChargeBody>(
            new Uri(Url(txid), UriKind.Relative), TestContext.Current.CancellationToken))!;

    private static async Task<ChargeBody> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ChargeBody>(TestContext.Current.CancellationToken))!;
}
