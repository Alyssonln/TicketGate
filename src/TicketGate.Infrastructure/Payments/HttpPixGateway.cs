using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using TicketGate.Application.Payments;

namespace TicketGate.Infrastructure.Payments;

/// <summary>Settings under <c>PixGateway</c>: where the Pix provider is and the API key it expects.</summary>
public sealed class PixGatewayOptions
{
    public const string Section = "PixGateway";

    /// <summary>The provider's base address; with Aspire, the service name (e.g. <c>https+http://fakepix-gateway</c>).</summary>
    public Uri? BaseUrl { get; set; }

    public string ApiKey { get; set; } = "";

    /// <summary>The key the provider signs its webhooks with; without one, every webhook is refused.</summary>
    public string WebhookSecret { get; set; } = "";
}

/// <summary>
/// Adapter: the Pix provider over BACEN's Pix API (<c>/cob/{txid}</c>), as the Fake Pix Gateway serves it.
/// Anything but the expected answer is a <see cref="PixGatewayUnavailableException"/>.
/// </summary>
internal sealed class HttpPixGateway(HttpClient http, IOptions<PixGatewayOptions> options) : IPixGateway
{
    private const string ApiKeyHeader = "X-Api-Key";
    private const string RemovedByReceiver = "REMOVIDA_PELO_USUARIO_RECEBEDOR";

    public async Task<PixCharge> CreateChargeAsync(PixChargeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var body = new CobPut(
            new CobCalendar((int)request.Lifetime.TotalSeconds),
            new CobAmount(request.Amount.ToString("0.00", CultureInfo.InvariantCulture)),
            request.Description);

        using var response = await SendAsync(HttpMethod.Put, request.Txid, JsonContent.Create(body), cancellationToken);
        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
        {
            throw new PixGatewayUnavailableException(
                $"The Pix gateway refused the Charge {request.Txid} ({(int)response.StatusCode}).");
        }

        var cob = await response.Content.ReadFromJsonAsync<Cob>(cancellationToken)
            ?? throw new PixGatewayUnavailableException("The Pix gateway answered without a Charge.");
        return new PixCharge(cob.Txid, cob.PixCopiaECola, cob.Calendario.Criacao.AddSeconds(cob.Calendario.Expiracao));
    }

    public async Task RemoveChargeAsync(string txid, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Patch, txid, JsonContent.Create(new CobRevision(RemovedByReceiver)), cancellationToken);

        // 400: the Charge is no longer active (paid or already removed), which is what removing wants to settle.
        if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.NotFound))
        {
            throw new PixGatewayUnavailableException($"The Pix gateway did not remove the Charge {txid} ({(int)response.StatusCode}).");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string txid, HttpContent content, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, new Uri($"cob/{txid}", UriKind.Relative)) { Content = content };
        message.Headers.Add(ApiKeyHeader, options.Value.ApiKey);

        try
        {
            return await http.SendAsync(message, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new PixGatewayUnavailableException("The Pix gateway could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PixGatewayUnavailableException("The Pix gateway took too long to answer.", exception);
        }
    }

    // BACEN's JSON (Portuguese names; amounts as strings).
    private sealed record CobPut(CobCalendar Calendario, CobAmount Valor, string SolicitacaoPagador);

    private sealed record CobCalendar(int Expiracao);

    private sealed record CobAmount(string Original);

    private sealed record CobRevision(string Status);

    private sealed record Cob(string Txid, CobIssued Calendario, string PixCopiaECola);

    private sealed record CobIssued(DateTimeOffset Criacao, int Expiracao);
}
