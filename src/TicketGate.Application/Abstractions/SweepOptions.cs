namespace TicketGate.Application.Abstractions;

/// <summary>
/// How the API runs one of its sweeps (use cases that settle what is overdue) by itself: on in development
/// (appsettings.Development.json). Off by default, because in production the API scales to zero and scheduled Jobs
/// run the sweeps (ADR 0004); off in tests too, which run them when the clock says so.
/// </summary>
public sealed class SweepOptions
{
    public bool Enabled { get; set; }

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);
}
