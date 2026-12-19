using System.Collections.Concurrent;
using TicketGate.Application.Emails;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>The mail server the API delivers to: records what it took, or refuses everything while <see cref="Fails"/>.</summary>
public sealed class EmailSenderDouble : IEmailSender
{
    private readonly ConcurrentQueue<OutgoingEmail> _sent = new();

    public bool Fails { get; set; }

    public IReadOnlyList<OutgoingEmail> Sent => [.. _sent];

    public Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            throw new InvalidOperationException("SMTP indisponível (dublê).");
        }

        _sent.Enqueue(email);
        return Task.CompletedTask;
    }

    public void Reset()
    {
        _sent.Clear();
        Fails = false;
    }
}

/// <summary>The real templates, unless a test says they fail (as a broken template would).</summary>
internal sealed class FailableEmailRenderer(IEmailRenderer templates, TicketGateApiFactory api) : IEmailRenderer, IAsyncDisposable
{
    public Task<string> RenderHtmlAsync(EmailContent content, CancellationToken cancellationToken) =>
        api.EmailTemplatesFail
            ? throw new InvalidOperationException("Template quebrado (dublê).")
            : templates.RenderHtmlAsync(content, cancellationToken);

    public ValueTask DisposeAsync() => templates is IAsyncDisposable disposable ? disposable.DisposeAsync() : ValueTask.CompletedTask;
}
