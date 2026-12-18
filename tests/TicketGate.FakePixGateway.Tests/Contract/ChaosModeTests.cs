using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TicketGate.FakePixGateway.Tests.Infrastructure;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>
/// The Fake Bank's chaos mode, only with <c>FakePix:DemoMode</c>: the payer forces what real integrations go through
/// (the webhook duplicated, out of order, late; a Pix after the Charge expired) to show the platform stays right.
/// </summary>
public sealed class ChaosModeTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    private const string Txid = ChargeContractTests.Txid;
    private const string OtherTxid = "outraCobranca0000000000000002";

    [Fact]
    public async Task Without_demo_mode_chaos_is_refused_and_the_charge_stays_unpaid()
    {
        await CreateChargeAsync(Txid);

        var payment = await PayAsync(Gateway, Txid, new ChaosBody(Duplicado: true));

        payment.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task Without_demo_mode_an_expired_charge_cannot_be_paid_anyway()
    {
        await CreateChargeAsync(Txid, expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromMinutes(20));

        (await PayAsync(Gateway, Txid, new ChaosBody(AposExpiracao: true))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task Without_demo_mode_the_page_has_no_chaos_controls()
    {
        await CreateChargeAsync(Txid);

        var html = await PageAsync(Gateway, Txid);

        html.ShouldNotContain("Modo caos");
    }

    [Fact]
    public async Task In_demo_mode_the_page_offers_the_chaos_controls()
    {
        await CreateChargeAsync(Txid);

        var html = await PageAsync(Gateway.DemoMode, Txid);

        html.ShouldContain("Modo caos");
        html.ShouldContain("Webhook duplicado");
        html.ShouldContain("Fora de ordem");
        html.ShouldContain("Atraso");
    }

    [Fact]
    public async Task In_demo_mode_an_ordinary_payment_still_works_without_chaos()
    {
        await CreateChargeAsync(Txid);

        (await PayAsync(Gateway.DemoMode, Txid, chaos: null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Gateway.DeliverWebhooksAsync();

        Gateway.Platform.Received.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_duplicated_webhook_is_delivered_twice_with_the_same_pix()
    {
        await CreateChargeAsync(Txid);

        var pix = await PaidAsync(Txid, new ChaosBody(Duplicado: true));
        await Gateway.DeliverWebhooksAsync();

        var deliveries = Gateway.Platform.Received;
        deliveries.Count.ShouldBe(2);
        deliveries.ShouldAllBe(d => d.Body == deliveries[0].Body);
        PixIn(deliveries[0]).ShouldBe([pix]);
        (await GetAsync(Txid)).Pix!.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_late_webhook_waits_for_the_delay_chosen()
    {
        await CreateChargeAsync(Txid);
        var pix = await PaidAsync(Txid, new ChaosBody(AtrasoSegundos: 30));

        Gateway.Clock.Advance(TimeSpan.FromSeconds(29));
        await Gateway.DeliverWebhooksAsync();
        Gateway.Platform.Received.ShouldBeEmpty();

        Gateway.Clock.Advance(TimeSpan.FromSeconds(1));
        await Gateway.DeliverWebhooksAsync();
        PixIn(Gateway.Platform.Received.ShouldHaveSingleItem()).ShouldBe([pix]);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(601)]
    public async Task A_delay_outside_zero_to_ten_minutes_is_refused(int seconds)
    {
        await CreateChargeAsync(Txid);

        (await PayAsync(Gateway.DemoMode, Txid, new ChaosBody(AtrasoSegundos: seconds))).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task An_out_of_order_webhook_is_overtaken_by_the_ones_queued_after_it()
    {
        await CreateChargeAsync(Txid);
        await CreateChargeAsync(OtherTxid);

        var first = await PaidAsync(Txid, new ChaosBody(ForaDeOrdem: true));
        Gateway.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await PaidAsync(OtherTxid, chaos: null);
        await Gateway.DeliverWebhooksAsync();
        Gateway.Clock.Advance(TimeSpan.FromSeconds(10));
        await Gateway.DeliverWebhooksAsync();

        Gateway.Platform.Received.Select(d => PixIn(d).ShouldHaveSingleItem()).ShouldBe([second, first]);
    }

    [Fact]
    public async Task A_duplicated_out_of_order_webhook_sends_the_copy_at_once_and_holds_the_original()
    {
        await CreateChargeAsync(Txid);

        await PaidAsync(Txid, new ChaosBody(Duplicado: true, ForaDeOrdem: true));
        await Gateway.DeliverWebhooksAsync();
        Gateway.Platform.Received.Count.ShouldBe(1);

        Gateway.Clock.Advance(TimeSpan.FromSeconds(10));
        await Gateway.DeliverWebhooksAsync();
        Gateway.Platform.Received.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Paying_after_the_expiry_concludes_an_expired_charge_and_notifies_the_platform()
    {
        await CreateChargeAsync(Txid, expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromMinutes(20));

        var pix = await PaidAsync(Txid, new ChaosBody(AposExpiracao: true));
        await Gateway.DeliverWebhooksAsync();

        pix.Horario.ShouldBe(GatewayFactory.InitialTime.AddMinutes(20));
        var charge = await GetAsync(Txid);
        charge.Status.ShouldBe("CONCLUIDA");
        charge.Pix.ShouldBe([pix]);
        PixIn(Gateway.Platform.Received.ShouldHaveSingleItem()).ShouldBe([pix]);
    }

    [Fact]
    public async Task Paying_after_the_expiry_still_refuses_a_removed_charge()
    {
        await CreateChargeAsync(Txid);
        var removal = await Gateway.CreatePlatformClient().PatchAsJsonAsync(
            ChargeContractTests.Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"),
            TestContext.Current.CancellationToken);
        removal.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await PayAsync(Gateway.DemoMode, Txid, new ChaosBody(AposExpiracao: true))).StatusCode
            .ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task In_demo_mode_the_page_of_an_expired_charge_offers_paying_anyway()
    {
        await CreateChargeAsync(Txid, expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromMinutes(20));

        var html = await PageAsync(Gateway.DemoMode, Txid);

        html.ShouldContain("expirou");
        html.ShouldContain("Pagar após a expiração");
    }

    private async Task CreateChargeAsync(string txid, int expiration = 900)
    {
        var response = await Gateway.CreatePlatformClient().PutAsJsonAsync(
            ChargeContractTests.Url(txid),
            new CreateChargeBody(new CalendarBody(expiration), new AmountBody("37.00"), "Pedido TG-7K3Q9X"),
            TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private async Task<PixBody> PaidAsync(string txid, ChaosBody? chaos)
    {
        var payment = await PayAsync(Gateway.DemoMode, txid, chaos);
        payment.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await payment.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The Fake Bank's payment, with the chaos options as its body (none: an ordinary payment).</summary>
    private static Task<HttpResponseMessage> PayAsync(WebApplicationFactory<Program> gateway, string txid, ChaosBody? chaos) =>
        gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{txid}/pagar", UriKind.Relative),
            chaos is null ? null : JsonContent.Create(chaos),
            TestContext.Current.CancellationToken);

    private static Task<string> PageAsync(WebApplicationFactory<Program> gateway, string txid) =>
        gateway.CreateClient().GetStringAsync(
            new Uri($"/simulador/{txid}", UriKind.Relative), TestContext.Current.CancellationToken);

    private async Task<ChargeBody> GetAsync(string txid) =>
        (await Gateway.CreatePlatformClient().GetFromJsonAsync<ChargeBody>(
            new Uri(ChargeContractTests.Url(txid), UriKind.Relative), TestContext.Current.CancellationToken))!;

    private static IReadOnlyList<PixBody> PixIn(WebhookDelivery delivery) =>
        JsonSerializer.Deserialize<WebhookBody>(delivery.Body, JsonSerializerOptions.Web)!.Pix;

    private sealed record WebhookBody(IReadOnlyList<PixBody> Pix);
}
