using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Cancellations;

/// <summary>Settings under <c>Cancellations</c>.</summary>
public sealed class CancellationOptions
{
    public const string Section = "Cancellations";

    /// <summary>
    /// The sweep refusing requests whose Event started, inside the API (development); production runs it as a
    /// scheduled Job instead.
    /// </summary>
    public SweepOptions Sweep { get; set; } = new();
}
