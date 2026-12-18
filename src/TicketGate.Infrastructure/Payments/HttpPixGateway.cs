using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
    private const string Active = "ATIVA";
    private const string Completed = "CONCLUIDA";
    private const string RemovedByReceiver = "REMOVIDA_PELO_USUARIO_RECEBEDOR";
    private const string RemovedByPsp = "REMOVIDA_PELO_PSP";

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

    public async Task<PixChargeState?> GetChargeAsync(string txid, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, txid, content: null, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new PixGatewayUnavailableException($"The Pix gateway did not return the Charge {txid} ({(int)response.StatusCode}).");
        }

        // An answer the platform cannot read is the provider failing, like no answer: the caller tries again later
        // instead of choking on it every time.
        try
        {
            var cob = await response.Content.ReadFromJsonAsync<CobState>(cancellationToken)
                ?? throw new PixGatewayUnavailableException("The Pix gateway answered without a Charge.");
            var status = cob.Status switch
            {
                Active => PixChargeStatus.Active,
                Completed => PixChargeStatus.Completed,
                RemovedByReceiver or RemovedByPsp => PixChargeStatus.Removed,
                _ => throw new PixGatewayUnavailableException($"The Pix gateway gave the Charge {txid} an unknown status, {cob.Status}."),
            };
            return new PixChargeState(
                cob.Txid,
                status,
                [.. (cob.Pix ?? []).Select(p => new PixPayment(
                    p.EndToEndId, p.Txid, decimal.Parse(p.Valor, NumberStyles.Number, CultureInfo.InvariantCulture), p.Horario))]);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException)
        {
            throw new PixGatewayUnavailableException($"The Pix gateway's answer for the Charge {txid} could not be read.", exception);
        }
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

    public async Task<PixRefundState> RequestRefundAsync(PixRefundRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var response = await SendToAsync(
            HttpMethod.Put,
            RefundPath(request.EndToEndId, request.RefundId),
            JsonContent.Create(new RefundPut(request.Amount.ToString("0.00", CultureInfo.InvariantCulture))),
            cancellationToken);

        // The provider turning it down (the Pix unknown to it, more than it brought in): asking again will not help.
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict)
        {
            return new PixRefundState(request.RefundId, PixRefundStatus.Refused, null);
        }

        if (response.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
        {
            throw new PixGatewayUnavailableException(
                $"The Pix gateway did not take the Devolução {request.RefundId} ({(int)response.StatusCode}).");
        }

        return await ReadRefundAsync(response, request.RefundId, cancellationToken);
    }

    public async Task<PixRefundState?> GetRefundAsync(string endToEndId, string refundId, CancellationToken cancellationToken)
    {
        using var response = await SendToAsync(HttpMethod.Get, RefundPath(endToEndId, refundId), content: null, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new PixGatewayUnavailableException($"The Pix gateway did not return the Devolução {refundId} ({(int)response.StatusCode}).");
        }

        return await ReadRefundAsync(response, refundId, cancellationToken);
    }

    private static string RefundPath(string endToEndId, string refundId) =>
        $"pix/{Uri.EscapeDataString(endToEndId)}/devolucao/{Uri.EscapeDataString(refundId)}";

    private static async Task<PixRefundState> ReadRefundAsync(
        HttpResponseMessage response, string refundId, CancellationToken cancellationToken)
    {
        try
        {
            var refund = await response.Content.ReadFromJsonAsync<BacenRefundJson>(cancellationToken)
                ?? throw new PixGatewayUnavailableException("The Pix gateway answered without a Devolução.");
            return refund.Status switch
            {
                BacenRefundJson.Processing => new PixRefundState(refundId, PixRefundStatus.Processing, null),
                BacenRefundJson.Done => new PixRefundState(refundId, PixRefundStatus.Completed, refund.Horario?.Liquidacao),
                BacenRefundJson.NotDone => new PixRefundState(refundId, PixRefundStatus.Refused, null),
                _ => throw new PixGatewayUnavailableException($"The Pix gateway gave the Devolução {refundId} an unknown status, {refund.Status}."),
            };
        }
        catch (JsonException exception)
        {
            throw new PixGatewayUnavailableException($"The Pix gateway's answer for the Devolução {refundId} could not be read.", exception);
        }
    }

    private Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string txid, HttpContent? content, CancellationToken cancellationToken) =>
        SendToAsync(method, $"cob/{txid}", content, cancellationToken);

    private async Task<HttpResponseMessage> SendToAsync(
        HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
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

    private sealed record CobState(string Txid, string Status, IReadOnlyList<CobPix>? Pix);

    private sealed record CobPix(string EndToEndId, string Txid, string Valor, DateTimeOffset Horario);

    private sealed record RefundPut(string Valor);
}
