using System.Net;
using System.Net.Http.Json;

namespace TicketGate.EndToEndTests.Infrastructure;

/// <summary>The Fake Bank's payment endpoint, with the chaos options the demo turns on.</summary>
public sealed class FakeBank(HttpClient client) : IDisposable
{
    /// <summary>Pays the Order's Charge (its txid is the Order's id in hex) as the chaos mode is told to.</summary>
    public async Task PayAsync(Guid orderId, ChaosBody chaos)
    {
        var response = await client.PostAsJsonAsync(
            new Uri($"/simulador/cob/{orderId:N}/pagar", UriKind.Relative), chaos, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    public void Dispose() => client.Dispose();
}

public sealed record ChaosBody(
    bool Duplicado = false, bool ForaDeOrdem = false, int? AtrasoSegundos = null, bool AposExpiracao = false);
