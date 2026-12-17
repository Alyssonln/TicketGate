using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace TicketGate.FakePixGateway;

/// <summary>
/// The platform proves who it is with a shared API key in the <c>X-Api-Key</c> header (BACEN uses OAuth2 + mTLS
/// instead). Checked before anything else, so a request without the key is a 401 whatever its body.
/// </summary>
internal static class ApiKeyMiddleware
{
    public const string Header = "X-Api-Key";

    /// <summary>Requires the key on every path under <paramref name="prefix"/>.</summary>
    public static void UseApiKeyFor(this WebApplication app, string prefix) =>
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments(prefix, StringComparison.Ordinal),
            branch => branch.Use(async (context, next) =>
            {
                var expected = context.RequestServices.GetRequiredService<IOptions<FakePixOptions>>().Value.ApiKey;
                var sent = context.Request.Headers[Header].ToString();
                if (sent.Length > 0
                    && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(sent), Encoding.UTF8.GetBytes(expected)))
                {
                    await next(context);
                    return;
                }

                await PixProblems.AccessDenied($"Envie a chave de API no cabeçalho {Header}.").ExecuteAsync(context);
            }));
}
