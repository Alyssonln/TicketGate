using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Payments;

/// <summary>Once its Order is paid, the Buyer's open checkout hears it at once, and nobody else does.</summary>
public sealed class OrderUpdatesTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task The_buyer_is_told_in_real_time_that_their_order_was_paid()
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await using var updates = await OrderUpdates.ListenAsync(Api, buyer);

        await new PixWebhooks(Api).PayAsync(order);

        (await updates.NextAsync()).ShouldBe(order.Id);
    }

    [Fact]
    public async Task Another_buyer_is_not_told()
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var order = await ana.PlacedAsync(@event, 1);
        await using var anasUpdates = await OrderUpdates.ListenAsync(Api, ana);
        await using var brunosUpdates = await OrderUpdates.ListenAsync(Api, bruno);

        await new PixWebhooks(Api).PayAsync(order);

        (await anasUpdates.NextAsync()).ShouldBe(order.Id);
        brunosUpdates.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_session_the_hub_refuses_the_connection()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Api.Server.BaseAddress, "/api/hubs/orders"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Api.Server.CreateHandler();
            })
            .Build();

        await Should.ThrowAsync<HttpRequestException>(() => connection.StartAsync(TestContext.Current.CancellationToken));
        await connection.DisposeAsync();
    }

    /// <summary>A Buyer's connection to the hub, as the checkout opens it, collecting the Orders it is told about.</summary>
    private sealed class OrderUpdates : IAsyncDisposable
    {
        private readonly HubConnection _connection;
        private readonly Channel<Guid> _changed = Channel.CreateUnbounded<Guid>();
        private readonly List<Guid> _received = [];

        private OrderUpdates(HubConnection connection)
        {
            _connection = connection;
            _connection.On<Guid>("OrderChanged", orderId =>
            {
                lock (_received)
                {
                    _received.Add(orderId);
                }

                _changed.Writer.TryWrite(orderId);
            });
        }

        public IReadOnlyList<Guid> Received
        {
            get
            {
                lock (_received)
                {
                    return [.. _received];
                }
            }
        }

        public static async Task<OrderUpdates> ListenAsync(TicketGateApiFactory api, BuyerSession buyer)
        {
            // TestServer has no WebSockets for a handler; long polling carries the same messages.
            var connection = new HubConnectionBuilder()
                .WithUrl(new Uri("https://localhost/api/hubs/orders"), options =>
                {
                    options.Transports = HttpTransportType.LongPolling;
                    options.HttpMessageHandlerFactory = _ =>
                        new CookieContainerHandler(buyer.Cookies) { InnerHandler = api.Server.CreateHandler() };
                })
                .Build();
            var updates = new OrderUpdates(connection);
            await connection.StartAsync(TestContext.Current.CancellationToken);
            return updates;
        }

        public async Task<Guid> NextAsync()
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(Patience);
            return await _changed.Reader.ReadAsync(timeout.Token);
        }

        public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
    }
}
