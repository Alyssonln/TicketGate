using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TicketGate.FakePixGateway.Tests.Infrastructure;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>
/// The platform gives a Pix back (BACEN's Devolução): requested by the Pix's endToEndId and the platform's own id,
/// processing for a while, then DEVOLVIDO, which the gateway tells the platform with a webhook.
/// </summary>
public sealed class RefundContractTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    private const string Txid = ChargeContractTests.Txid;
    private const string RefundId = "0193f7a1b2c37d4e8f9a0b1c2d3e4f99";

    [Fact]
    public async Task A_refund_of_a_received_pix_starts_processing()
    {
        var pix = await PaidPixAsync();

        var response = await RequestAsync(pix.EndToEndId, RefundId, "37.00");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var refund = await ReadAsync(response);
        refund.Id.ShouldBe(RefundId);
        refund.Valor.ShouldBe("37.00");
        refund.Status.ShouldBe("EM_PROCESSAMENTO");
        refund.Horario.ShouldBe(new RefundTimesBody(Gateway.Clock.GetUtcNow()));
        refund.RtrId.Length.ShouldBe(32);
        refund.RtrId.ShouldStartWith("D");
    }

    [Fact]
    public async Task Once_processed_the_refund_reads_as_devolvido()
    {
        var pix = await PaidPixAsync();
        var requested = await ReadAsync(await RequestAsync(pix.EndToEndId, RefundId, "37.00"));
        Gateway.Clock.Advance(TimeSpan.FromSeconds(5));

        var refund = await ReadAsync(await GetAsync(pix.EndToEndId, RefundId));

        refund.Status.ShouldBe("DEVOLVIDO");
        refund.Horario.ShouldBe(new RefundTimesBody(requested.Horario.Solicitacao, Gateway.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task The_platform_is_told_by_webhook_once_the_refund_is_done()
    {
        var pix = await PaidPixAsync();
        await Gateway.DeliverWebhooksAsync();
        await RequestAsync(pix.EndToEndId, RefundId, "37.00");

        await Gateway.DeliverWebhooksAsync();
        Gateway.Platform.Received.Count.ShouldBe(1);

        Gateway.Clock.Advance(TimeSpan.FromSeconds(5));
        await Gateway.DeliverWebhooksAsync();

        var body = JsonSerializer.Deserialize<RefundWebhookBody>(Gateway.Platform.Received[1].Body, JsonSerializerOptions.Web)!;
        var notified = body.Pix.ShouldHaveSingleItem();
        notified.EndToEndId.ShouldBe(pix.EndToEndId);
        notified.Txid.ShouldBe(Txid);
        var refund = notified.Devolucoes.ShouldNotBeNull().ShouldHaveSingleItem();
        refund.Id.ShouldBe(RefundId);
        refund.Valor.ShouldBe("37.00");
        refund.Status.ShouldBe("DEVOLVIDO");
        refund.Horario.Liquidacao.ShouldBe(Gateway.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Requesting_the_same_refund_again_returns_it_without_refunding_twice()
    {
        var pix = await PaidPixAsync();
        var first = await ReadAsync(await RequestAsync(pix.EndToEndId, RefundId, "37.00"));

        var again = await RequestAsync(pix.EndToEndId, RefundId, "37.00");

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(again)).ShouldBe(first);
        (await RequestAsync(pix.EndToEndId, "outradevolucao", "0.01")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task More_than_was_received_cannot_be_given_back()
    {
        var pix = await PaidPixAsync();
        (await RequestAsync(pix.EndToEndId, "parte1", "30.00")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var response = await RequestAsync(pix.EndToEndId, "parte2", "7.01");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RequestAsync(pix.EndToEndId, "parte3", "7.00")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("0.00")]
    [InlineData("-1.00")]
    [InlineData("abc")]
    public async Task A_refund_needs_a_positive_amount(string amount)
    {
        var pix = await PaidPixAsync();

        (await RequestAsync(pix.EndToEndId, RefundId, amount)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_refund_of_an_unknown_pix_is_not_found()
    {
        (await RequestAsync("E99999999202612161200XXXXXXXXXXX", RefundId, "1.00")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetAsync("E99999999202612161200XXXXXXXXXXX", RefundId)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Refunds_need_the_api_key()
    {
        var pix = await PaidPixAsync();

        var response = await Gateway.CreateClient().PutAsJsonAsync(
            Url(pix.EndToEndId, RefundId), new RequestRefundBody("37.00"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<PixBody> PaidPixAsync()
    {
        var client = Gateway.CreatePlatformClient();
        (await client.PutAsJsonAsync(
            new Uri($"/cob/{Txid}", UriKind.Relative),
            new CreateChargeBody(new CalendarBody(900), new AmountBody("37.00")),
            TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var paid = await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), null, TestContext.Current.CancellationToken);
        return (await paid.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
    }

    private Task<HttpResponseMessage> RequestAsync(string endToEndId, string refundId, string amount) =>
        Gateway.CreatePlatformClient().PutAsJsonAsync(
            Url(endToEndId, refundId), new RequestRefundBody(amount), TestContext.Current.CancellationToken);

    private Task<HttpResponseMessage> GetAsync(string endToEndId, string refundId) =>
        Gateway.CreatePlatformClient().GetAsync(Url(endToEndId, refundId), TestContext.Current.CancellationToken);

    private static Uri Url(string endToEndId, string refundId) => new($"/pix/{endToEndId}/devolucao/{refundId}", UriKind.Relative);

    private static async Task<RefundBody> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<RefundBody>(TestContext.Current.CancellationToken))!;

    private sealed record RefundWebhookBody(IReadOnlyList<PixWithRefundsBody> Pix);
}
