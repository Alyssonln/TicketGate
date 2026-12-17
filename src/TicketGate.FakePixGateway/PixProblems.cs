namespace TicketGate.FakePixGateway;

/// <summary>Errors as BACEN's Pix API types them: problems (RFC 9457) whose type is <c>https://pix.bcb.gov.br/api/v2/error/...</c>.</summary>
internal static class PixProblems
{
    /// <summary>The operation is not allowed on this Charge (BACEN's <c>CobOperacaoInvalida</c>).</summary>
    public static IResult InvalidOperation(int status, string detail) => Problem("CobOperacaoInvalida", status, detail);

    public static IResult ChargeNotFound(string txid) =>
        Problem("CobNaoEncontrado", StatusCodes.Status404NotFound, $"Nenhuma cobrança com o txid {txid}.");

    public static IResult AccessDenied(string detail) => Problem("AcessoNegado", StatusCodes.Status401Unauthorized, detail);

    private static IResult Problem(string type, int status, string detail) =>
        Results.Problem(type: $"https://pix.bcb.gov.br/api/v2/error/{type}", title: type, statusCode: status, detail: detail);
}
