using System.Text.RegularExpressions;
using Microsoft.Playwright;
using TicketGate.EndToEndTests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace TicketGate.EndToEndTests;

/// <summary>
/// What a recruiter does in the demo, in a real browser on the real stack: buy, pay on the Fake Bank, see the Ticket and
/// get in at the door; or let the Reservation run out.
/// </summary>
[Collection(nameof(UsesApp))]
public sealed partial class PurchaseInTheBrowserTests(TicketGateApp app, Chromium chromium)
    : IClassFixture<Chromium>, IAsyncLifetime
{
    /// <summary>The seeded Event happening now: its Tickets are still on sale and its door is open.</summary>
    private const string EventHappeningNow = "Sunset Eletrônico";

    /// <summary>For what the platform hears of asynchronously (the Pix, the end of the Reservation).</summary>
    private static readonly LocatorAssertionsToBeVisibleOptions Patiently = new() { Timeout = 60_000 };

    private readonly List<BrowserSession> _sessions = [];

    [Fact]
    public async Task A_visitor_buys_pays_on_the_fake_bank_sees_the_ticket_and_gets_in_once()
    {
        var buyer = await EnterAsync("comprador", "Experimentar como Comprador", "Meus ingressos");
        var orderCode = await OrderOneTicketAsync(buyer);

        // Pays in the Fake Bank's own tab; the checkout finds out by itself.
        var bank = await buyer.NewTabAsync(() => buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Simular pagamento (demo)" }).ClickAsync());
        await bank.GetByRole(AriaRole.Button, new() { NameRegex = PayButton() }).ClickAsync();
        await Expect(bank.GetByText("Identificador da transação")).ToBeVisibleAsync(Patiently);
        await Expect(buyer.Page.GetByRole(AriaRole.Heading, new() { Name = "Pagamento confirmado" })).ToBeVisibleAsync(Patiently);

        await buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Ver meus ingressos" }).ClickAsync();
        var ticket = buyer.Page.GetByRole(AriaRole.Article).Filter(new() { HasText = $"Pedido {orderCode}" });
        await Expect(ticket).ToHaveCountAsync(1);
        await Expect(ticket.GetByRole(AriaRole.Img, new() { Name = "QR code do ingresso" })).ToBeVisibleAsync();
        var ticketCode = await ticket.GetByTitle("Código do ingresso").InnerTextAsync();

        // The door, in the Administrator's browser: in once, refused the second time.
        var door = await EnterAsync("administrador", "Entrar como Administrador", "Eventos");
        await door.Page.GetByRole(AriaRole.Link, new() { Name = "Check-in" }).First.ClickAsync();
        await door.Page.GetByRole(AriaRole.Combobox).SelectOptionAsync(new SelectOptionValue { Label = EventHappeningNow });
        var reading = door.Page.GetByRole(AriaRole.Status, new() { Name = "Resultado da leitura" });
        await CheckInAsync(door, ticketCode);
        await Expect(reading.GetByText("Entrada liberada")).ToBeVisibleAsync();
        await CheckInAsync(door, ticketCode);
        await Expect(reading.GetByText("Entrada recusada")).ToBeVisibleAsync();
        await Expect(reading.GetByText("Já utilizado em")).ToBeVisibleAsync();

        await buyer.Page.ReloadAsync();
        await Expect(ticket.GetByText("Utilizado em")).ToBeVisibleAsync();
        await Expect(ticket.GetByRole(AriaRole.Img, new() { Name = "QR code do ingresso" })).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task An_order_nobody_pays_expires_and_its_buyer_can_choose_again()
    {
        var buyer = await EnterAsync("comprador", "Experimentar como Comprador", "Meus ingressos");
        var orderCode = await OrderOneTicketAsync(buyer);
        await Expect(buyer.Page.GetByRole(AriaRole.Status, new() { Name = "Reserva" })).ToContainTextAsync(Countdown());

        var expired = buyer.Page.GetByRole(AriaRole.Heading, new() { Name = "O tempo da reserva acabou" });
        await Expect(expired).ToBeVisibleAsync(Patiently);
        await Expect(buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Simular pagamento (demo)" })).ToHaveCountAsync(0);

        // Not just this page's countdown: the platform says so too, and no Ticket came of it.
        await buyer.Page.ReloadAsync();
        await Expect(expired).ToBeVisibleAsync();
        await buyer.Page.GetByRole(AriaRole.Link, new() { Name = "Meus ingressos" }).First.ClickAsync();
        await Expect(buyer.Page.GetByRole(AriaRole.Article).First).ToBeVisibleAsync();
        await Expect(buyer.Page.GetByText($"Pedido {orderCode}")).ToHaveCountAsync(0);

        // The Reservation no longer holds the Buyer back: a new Order, not the old one.
        (await OrderOneTicketAsync(buyer)).ShouldNotBe(orderCode);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>
    /// A browser of their own for <paramref name="who"/>, in through one of the demo's one-click entries on the banner,
    /// once the page it leads to is there.
    /// </summary>
    private async Task<BrowserSession> EnterAsync(string who, string entry, string landsOn)
    {
        var session = await chromium.OpenAsync(app.Spa, who);
        _sessions.Add(session);
        await session.Page.GotoAsync("/");
        await session.Page.GetByRole(AriaRole.Button, new() { Name = entry }).ClickAsync();
        await Expect(session.Page.GetByRole(AriaRole.Heading, new() { Name = landsOn, Level = 1 })).ToBeVisibleAsync(Patiently);
        return session;
    }

    /// <summary>From the home page to the checkout of one Ticket of the Event happening now; returns the Order's code.</summary>
    private static async Task<string> OrderOneTicketAsync(BrowserSession buyer)
    {
        var page = buyer.Page;
        await page.GotoAsync("/");
        await page.GetByRole(AriaRole.Link, new() { Name = EventHappeningNow }).First.ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Quantos ingressos?" })
            .GetByRole(AriaRole.Button, new() { Name = "1", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Comprar Pista" }).ClickAsync();

        await Expect(page.GetByRole(AriaRole.Img, new() { Name = "QR code do Pix" })).ToBeVisibleAsync();
        var summary = page.GetByRole(AriaRole.Complementary, new() { Name = "Resumo do pedido" });
        await Expect(summary).ToContainTextAsync("1 × Pista");
        return OrderCode().Match(await summary.InnerTextAsync()).Value;
    }

    private static async Task CheckInAsync(BrowserSession door, string ticketCode)
    {
        await door.Page.GetByLabel("Código do ingresso").FillAsync(ticketCode);
        await door.Page.GetByRole(AriaRole.Button, new() { Name = "Validar" }).ClickAsync();
    }

    [GeneratedRegex("^Pagar R\\$")]
    private static partial Regex PayButton();

    [GeneratedRegex(@"reservados por 00:\d\d")]
    private static partial Regex Countdown();

    [GeneratedRegex("TG-[A-Z0-9]{6}")]
    private static partial Regex OrderCode();
}
