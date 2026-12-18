using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using TicketGate.Application.Payments;
using TicketGate.FakePixGateway.Tests.Infrastructure;
using TicketGate.Infrastructure.Payments;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>
/// The platform's adapter (TicketGate.Infrastructure) against the real gateway: what the platform sends is what
/// the gateway understands, and back.
/// </summary>
public sealed class PlatformAdapterTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    private const string Txid = ChargeContractTests.Txid;

    [Fact]
    public async Task The_platform_creates_a_charge_and_gets_its_br_code_and_expiry()
    {
        var charge = await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido TG-7K3Q9X"), TestContext.Current.CancellationToken);

        charge.Txid.ShouldBe(Txid);
        charge.ExpiresAt.ShouldBe(GatewayFactory.InitialTime.AddMinutes(15));
        BrCodeReader.HasValidCrc(charge.PixCopiaECola).ShouldBeTrue();
        var stored = await GetAsync();
        stored.Valor.Original.ShouldBe("37.00");
        stored.SolicitacaoPagador.ShouldBe("Pedido TG-7K3Q9X");
        stored.PixCopiaECola.ShouldBe(charge.PixCopiaECola);
    }

    [Fact]
    public async Task Creating_again_returns_the_same_charge()
    {
        var request = new PixChargeRequest(Txid, 180.5m, TimeSpan.FromMinutes(15), "Pedido TG-7K3Q9X");
        var first = await Adapter().CreateChargeAsync(request, TestContext.Current.CancellationToken);

        var again = await Adapter().CreateChargeAsync(request, TestContext.Current.CancellationToken);

        again.ShouldBe(first);
    }

    [Fact]
    public async Task The_platform_removes_an_unpaid_charge()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);

        await Adapter().RemoveChargeAsync(Txid, TestContext.Current.CancellationToken);

        (await GetAsync()).Status.ShouldBe("REMOVIDA_PELO_USUARIO_RECEBEDOR");
    }

    [Fact]
    public async Task Removing_a_charge_that_was_already_paid_leaves_it_paid()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);

        await Adapter().RemoveChargeAsync(Txid, TestContext.Current.CancellationToken);

        (await GetAsync()).Status.ShouldBe("CONCLUIDA");
    }

    [Fact]
    public async Task The_platform_asks_for_an_unpaid_charge_and_finds_it_active_without_pix()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);

        var charge = await Adapter().GetChargeAsync(Txid, TestContext.Current.CancellationToken);

        charge!.Status.ShouldBe(PixChargeStatus.Active);
        charge.Payments.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_platform_asks_for_a_paid_charge_and_gets_its_pix_even_without_a_webhook()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        var paid = await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);
        var pix = (await paid.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;

        var charge = await Adapter().GetChargeAsync(Txid, TestContext.Current.CancellationToken);

        charge!.Status.ShouldBe(PixChargeStatus.Completed);
        charge.Payments.ShouldBe([new PixPayment(pix.EndToEndId, Txid, 37m, pix.Horario)]);
    }

    [Fact]
    public async Task The_platform_asks_for_a_removed_charge_and_finds_it_removed()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        await Adapter().RemoveChargeAsync(Txid, TestContext.Current.CancellationToken);

        (await Adapter().GetChargeAsync(Txid, TestContext.Current.CancellationToken))!.Status.ShouldBe(PixChargeStatus.Removed);
    }

    [Fact]
    public async Task The_platform_asks_for_a_charge_the_gateway_never_issued_and_gets_none()
    {
        (await Adapter().GetChargeAsync(Txid, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task With_a_wrong_api_key_the_gateway_is_unavailable_to_the_platform()
    {
        var adapter = Adapter(apiKey: "chave-errada");

        await Should.ThrowAsync<PixGatewayUnavailableException>(() => adapter.CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_platform_reads_the_pix_from_the_gateways_signed_webhook()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        var paid = await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);
        var pix = (await paid.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
        await Gateway.DeliverWebhooksAsync();
        var delivery = Gateway.Platform.Received.Single();

        var reading = WebhookReader().Read(delivery.Body, delivery.Timestamp, delivery.Signature);

        reading.ShouldBe(
            new PixWebhookReading.Payments([new PixPayment(pix.EndToEndId, Txid, 37m, pix.Horario)], []), new PaymentsComparer());
    }

    [Fact]
    public async Task The_platform_asks_for_a_refund_which_processes_then_is_given_back()
    {
        var pix = await PaidPixAsync();
        const string RefundId = "0193f7a1b2c37d4e8f9a0b1c2d3e4f99";

        var requested = await Adapter().RequestRefundAsync(
            new PixRefundRequest(pix.EndToEndId, RefundId, 37m), TestContext.Current.CancellationToken);

        requested.ShouldBe(new PixRefundState(RefundId, PixRefundStatus.Processing, null));
        Gateway.Clock.Advance(TimeSpan.FromSeconds(5));
        (await Adapter().GetRefundAsync(pix.EndToEndId, RefundId, TestContext.Current.CancellationToken))
            .ShouldBe(new PixRefundState(RefundId, PixRefundStatus.Completed, Gateway.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_refund_the_gateway_cannot_do_is_refused_and_one_never_asked_for_is_none()
    {
        var pix = await PaidPixAsync();

        var refused = await Adapter().RequestRefundAsync(
            new PixRefundRequest(pix.EndToEndId, "demais", 37.01m), TestContext.Current.CancellationToken);

        refused.Status.ShouldBe(PixRefundStatus.Refused);
        (await Adapter().GetRefundAsync(pix.EndToEndId, "nenhuma", TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task The_platform_reads_the_concluded_refund_from_the_gateways_webhook()
    {
        var pix = await PaidPixAsync();
        await Gateway.DeliverWebhooksAsync();
        const string RefundId = "0193f7a1b2c37d4e8f9a0b1c2d3e4f99";
        await Adapter().RequestRefundAsync(new PixRefundRequest(pix.EndToEndId, RefundId, 37m), TestContext.Current.CancellationToken);
        Gateway.Clock.Advance(TimeSpan.FromSeconds(5));
        await Gateway.DeliverWebhooksAsync();
        var delivery = Gateway.Platform.Received[1];

        var reading = WebhookReader().Read(delivery.Body, delivery.Timestamp, delivery.Signature);

        reading.ShouldBe(
            new PixWebhookReading.Payments([], [new PixRefundNotice(pix.EndToEndId, RefundId, Gateway.Clock.GetUtcNow())]),
            new PaymentsComparer());
    }

    [Fact]
    public async Task The_platform_refuses_a_webhook_signed_with_another_secret()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);
        await Gateway.DeliverWebhooksAsync();
        var delivery = Gateway.Platform.Received.Single();

        var reading = WebhookReader("outro-segredo").Read(delivery.Body, delivery.Timestamp, delivery.Signature);

        reading.ShouldBeOfType<PixWebhookReading.Rejected>();
    }

    private async Task<PixBody> PaidPixAsync()
    {
        await Adapter().CreateChargeAsync(
            new PixChargeRequest(Txid, 37m, TimeSpan.FromMinutes(15), "Pedido"), TestContext.Current.CancellationToken);
        var paid = await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);
        return (await paid.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
    }

    private HmacPixWebhookReader WebhookReader(string secret = GatewayFactory.WebhookSecret) =>
        new(Options.Create(new PixGatewayOptions { WebhookSecret = secret }), Gateway.Clock);

    /// <summary>Records compare their lists by reference; this compares the Pix in them.</summary>
    private sealed class PaymentsComparer : IEqualityComparer<PixWebhookReading>
    {
        public bool Equals(PixWebhookReading? x, PixWebhookReading? y) =>
            x is PixWebhookReading.Payments a && y is PixWebhookReading.Payments b
            && a.Pix.SequenceEqual(b.Pix) && a.Refunds.SequenceEqual(b.Refunds);

        public int GetHashCode(PixWebhookReading obj) => 0;
    }

    private HttpPixGateway Adapter(string apiKey = GatewayFactory.ApiKey) =>
        new(Gateway.CreateClient(), Options.Create(new PixGatewayOptions { ApiKey = apiKey }));

    private async Task<ChargeBody> GetAsync() =>
        (await Gateway.CreatePlatformClient().GetFromJsonAsync<ChargeBody>(
            new Uri(ChargeContractTests.Url(Txid), UriKind.Relative), TestContext.Current.CancellationToken))!;
}
