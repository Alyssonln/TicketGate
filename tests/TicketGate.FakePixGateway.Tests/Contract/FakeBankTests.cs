using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using TicketGate.FakePixGateway.Tests.Infrastructure;

namespace TicketGate.FakePixGateway.Tests.Contract;

/// <summary>The Fake Bank: the page where someone pays a Charge, and its endpoint for automated tests.</summary>
public sealed partial class FakeBankTests(GatewayFixture fixture) : GatewayTest(fixture)
{
    private const string Txid = ChargeContractTests.Txid;

    [Fact]
    public async Task Paying_an_active_charge_concludes_it_with_an_end_to_end_id()
    {
        await CreateChargeAsync();
        Gateway.Clock.Advance(TimeSpan.FromMinutes(3));

        var payment = await PayAsync(Txid);

        payment.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pix = (await payment.Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;
        pix.Txid.ShouldBe(Txid);
        pix.Valor.ShouldBe("37.00");
        pix.Horario.ShouldBe(GatewayFactory.InitialTime.AddMinutes(3));
        // "E" + the payer's ISPB (8 digits) + yyyyMMddHHmm + 11 characters: 32 in all.
        EndToEndId().IsMatch(pix.EndToEndId).ShouldBeTrue(pix.EndToEndId);
        pix.EndToEndId.Substring(9, 12).ShouldBe("202612161203");

        var charge = await GetAsync(Txid);
        charge.Status.ShouldBe("CONCLUIDA");
        charge.Pix.ShouldBe([pix]);
    }

    [Fact]
    public async Task A_charge_is_paid_only_once()
    {
        await CreateChargeAsync();
        await PayAsync(Txid);

        var second = await PayAsync(Txid);

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetAsync(Txid)).Pix!.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Of_simultaneous_payments_exactly_one_goes_through()
    {
        await CreateChargeAsync();

        var payments = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PayAsync(Txid)));

        payments.Count(p => p.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        payments.Count(p => p.StatusCode == HttpStatusCode.Conflict).ShouldBe(9);
    }

    [Fact]
    public async Task An_expired_charge_cannot_be_paid()
    {
        await CreateChargeAsync(expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromSeconds(900));

        var payment = await PayAsync(Txid);

        payment.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetAsync(Txid)).Status.ShouldBe("ATIVA");
    }

    [Fact]
    public async Task A_charge_can_be_paid_until_the_last_second()
    {
        await CreateChargeAsync(expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromSeconds(899));

        (await PayAsync(Txid)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_removed_charge_cannot_be_paid()
    {
        await CreateChargeAsync();
        await Gateway.CreatePlatformClient().PatchAsJsonAsync(
            ChargeContractTests.Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"),
            TestContext.Current.CancellationToken);

        (await PayAsync(Txid)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_paid_charge_cannot_be_removed()
    {
        await CreateChargeAsync();
        await PayAsync(Txid);

        var removal = await Gateway.CreatePlatformClient().PatchAsJsonAsync(
            ChargeContractTests.Url(Txid), new RemoveChargeBody("REMOVIDA_PELO_USUARIO_RECEBEDOR"),
            TestContext.Current.CancellationToken);

        removal.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync(Txid)).Status.ShouldBe("CONCLUIDA");
    }

    [Fact]
    public async Task Paying_an_unknown_charge_is_not_found()
    {
        (await PayAsync(Txid)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_page_shows_the_amount_and_the_receiver_with_a_pay_button()
    {
        await CreateChargeAsync();

        var page = await Gateway.CreateClient().GetAsync(
            new Uri($"/simulador/{Txid}", UriKind.Relative), TestContext.Current.CancellationToken);

        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        page.Content.Headers.ContentType?.MediaType.ShouldBe("text/html");
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        html.ShouldContain("R$ 37,00");
        html.ShouldContain("TICKETGATE DEMO");
        html.ShouldContain("Pedido TG-7K3Q9X");
        html.ShouldContain("<button");
        html.ShouldContain("Pagar");
    }

    [Fact]
    public async Task The_page_of_a_paid_charge_shows_its_end_to_end_id_and_no_pay_button()
    {
        await CreateChargeAsync();
        var pix = (await (await PayAsync(Txid)).Content.ReadFromJsonAsync<PixBody>(TestContext.Current.CancellationToken))!;

        var html = await Gateway.CreateClient().GetStringAsync(
            new Uri($"/simulador/{Txid}", UriKind.Relative), TestContext.Current.CancellationToken);

        html.ShouldContain(pix.EndToEndId);
        html.ShouldNotContain("<button");
    }

    [Fact]
    public async Task The_page_of_an_expired_charge_has_no_pay_button()
    {
        await CreateChargeAsync(expiration: 900);
        Gateway.Clock.Advance(TimeSpan.FromMinutes(20));

        var html = await Gateway.CreateClient().GetStringAsync(
            new Uri($"/simulador/{Txid}", UriKind.Relative), TestContext.Current.CancellationToken);

        html.ShouldContain("expirou");
        html.ShouldNotContain("<button");
    }

    [Fact]
    public async Task The_page_of_an_unknown_charge_is_not_found()
    {
        var page = await Gateway.CreateClient().GetAsync(
            new Uri($"/simulador/{Txid}", UriKind.Relative), TestContext.Current.CancellationToken);

        page.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Text_from_the_platform_is_escaped_on_the_page()
    {
        await Gateway.CreatePlatformClient().PutAsJsonAsync(
            ChargeContractTests.Url(Txid),
            new CreateChargeBody(new CalendarBody(900), new AmountBody("37.00"), "<script>alert(1)</script>"),
            TestContext.Current.CancellationToken);

        var html = await Gateway.CreateClient().GetStringAsync(
            new Uri($"/simulador/{Txid}", UriKind.Relative), TestContext.Current.CancellationToken);

        html.ShouldNotContain("<script>alert(1)</script>");
        html.ShouldContain("&lt;script&gt;alert(1)&lt;/script&gt;");
    }

    private async Task CreateChargeAsync(int expiration = 900)
    {
        var response = await Gateway.CreatePlatformClient().PutAsJsonAsync(
            ChargeContractTests.Url(Txid),
            new CreateChargeBody(new CalendarBody(expiration), new AmountBody("37.00"), "Pedido TG-7K3Q9X"),
            TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    /// <summary>The Fake Bank is the payer's side: it takes no API key.</summary>
    private Task<HttpResponseMessage> PayAsync(string txid) =>
        Gateway.CreateClient().PostAsync(
            new Uri($"/simulador/cob/{txid}/pagar", UriKind.Relative), content: null, TestContext.Current.CancellationToken);

    private async Task<ChargeBody> GetAsync(string txid) =>
        (await Gateway.CreatePlatformClient().GetFromJsonAsync<ChargeBody>(
            new Uri(ChargeContractTests.Url(txid), UriKind.Relative), TestContext.Current.CancellationToken))!;

    [GeneratedRegex("^E[0-9]{8}[0-9]{12}[a-zA-Z0-9]{11}$")]
    private static partial Regex EndToEndId();
}
