using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TicketGate.FakePixGateway.Tests.Infrastructure;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>
/// When a Charge is paid, the gateway tells the platform with a webhook in BACEN's format, signed with HMAC-SHA256
/// over a timestamp and the body, and tries again with exponential backoff until the platform answers 2xx.
/// </summary>
public sealed class WebhookTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    private const string Txid = ChargeContractTests.Txid;

    [Fact]
    public async Task Paying_a_charge_sends_the_platform_the_pix_in_bacens_format()
    {
        await CreateChargeAsync();
        var pix = await PayAsync();

        await Gateway.DeliverWebhooksAsync();

        var delivery = Gateway.Platform.Received.ShouldHaveSingleItem();
        delivery.Url.ShouldBe(GatewayFactory.WebhookUrl);
        var body = JsonSerializer.Deserialize<WebhookBody>(delivery.Body, JsonSerializerOptions.Web)!;
        body.Pix.ShouldBe([pix]);
    }

    [Fact]
    public async Task The_webhook_is_signed_over_its_timestamp_and_body()
    {
        await CreateChargeAsync();
        await PayAsync();
        Gateway.Clock.Advance(TimeSpan.FromSeconds(1));

        await Gateway.DeliverWebhooksAsync();

        var delivery = Gateway.Platform.Received.Single();
        delivery.Timestamp.ShouldBe(Gateway.Clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        var expected = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(GatewayFactory.WebhookSecret),
            Encoding.UTF8.GetBytes($"{delivery.Timestamp}.{delivery.Body}"));
        delivery.Signature.ShouldBe("sha256=" + Convert.ToHexStringLower(expected));
    }

    [Fact]
    public async Task A_webhook_is_delivered_once_the_platform_took_it()
    {
        await CreateChargeAsync();
        await PayAsync();
        await Gateway.DeliverWebhooksAsync();
        Gateway.Clock.Advance(TimeSpan.FromHours(1));

        await Gateway.DeliverWebhooksAsync();

        Gateway.Platform.Received.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Without_a_2xx_the_webhook_is_retried_with_exponential_backoff()
    {
        await CreateChargeAsync();
        await PayAsync();
        Gateway.Platform.AnswerWith(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable);

        await Gateway.DeliverWebhooksAsync(); // 1st attempt: 500
        Gateway.Clock.Advance(TimeSpan.FromSeconds(4));
        await Gateway.DeliverWebhooksAsync(); // not due yet
        Gateway.Clock.Advance(TimeSpan.FromSeconds(1));
        await Gateway.DeliverWebhooksAsync(); // 2nd, 5 s after the 1st: 503
        Gateway.Clock.Advance(TimeSpan.FromSeconds(9));
        await Gateway.DeliverWebhooksAsync(); // not due yet
        Gateway.Clock.Advance(TimeSpan.FromSeconds(1));
        await Gateway.DeliverWebhooksAsync(); // 3rd, 10 s after the 2nd: 200
        Gateway.Clock.Advance(TimeSpan.FromMinutes(10));
        await Gateway.DeliverWebhooksAsync(); // delivered: nothing more

        var received = Gateway.Platform.Received;
        received.Count.ShouldBe(3);
        received.Select(d => d.Body).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task After_six_failed_attempts_the_gateway_gives_up()
    {
        await CreateChargeAsync();
        await PayAsync();
        Gateway.Platform.AnswerWith([.. Enumerable.Repeat(HttpStatusCode.InternalServerError, 10)]);

        for (var i = 0; i < 10; i++)
        {
            await Gateway.DeliverWebhooksAsync();
            Gateway.Clock.Advance(TimeSpan.FromMinutes(10));
        }

        Gateway.Platform.Received.Count.ShouldBe(6);
    }

    [Fact]
    public async Task A_charge_that_was_not_paid_sends_no_webhook()
    {
        await CreateChargeAsync();

        await Gateway.DeliverWebhooksAsync();

        Gateway.Platform.Received.ShouldBeEmpty();
    }

    private async Task CreateChargeAsync()
    {
        var response = await Gateway.CreatePlatformClient().PutAsJsonAsync(
            ChargeContractTests.Url(Txid),
            new CreateChargeBody(new CalendarBody(900), new AmountBody("37.00"), "Pedido TG-7K3Q9X"),
            TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private async Task<PixBody> PayAsync()
    {
        var response = await Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{Txid}/pagar", UriKind.Relative), content: null, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
    }

    private sealed record WebhookBody(IReadOnlyList<PixBody> Pix);
}
