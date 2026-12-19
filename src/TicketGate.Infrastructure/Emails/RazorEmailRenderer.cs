using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using TicketGate.Application.Emails;
using TicketGate.Infrastructure.Emails.Templates;

namespace TicketGate.Infrastructure.Emails;

/// <summary>Renders each e-mail's Razor component to static HTML, on the server (no browser, no circuit).</summary>
internal sealed class RazorEmailRenderer(IServiceProvider services, ILoggerFactory loggerFactory) : IEmailRenderer, IAsyncDisposable
{
    private readonly HtmlRenderer _renderer = new(services, loggerFactory);

    public Task<string> RenderHtmlAsync(EmailContent content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        var template = content switch
        {
            OrderPlacedEmail => typeof(OrderPlacedTemplate),
            OrderPaidEmail => typeof(OrderPaidTemplate),
            OrderExpiredEmail => typeof(OrderExpiredTemplate),
            RefundCompletedEmail => typeof(RefundCompletedTemplate),
            CancellationDecidedEmail => typeof(CancellationDecidedTemplate),
            _ => throw new ArgumentException($"No template for {content.GetType().Name}.", nameof(content)),
        };

        return _renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Email"] = content });
            var output = await _renderer.RenderComponentAsync(template, parameters);
            return "<!DOCTYPE html>\n" + output.ToHtmlString();
        });
    }

    public ValueTask DisposeAsync() => _renderer.DisposeAsync();
}
