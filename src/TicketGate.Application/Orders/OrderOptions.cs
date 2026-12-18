namespace TicketGate.Application.Orders;

/// <summary>Settings under <c>Orders</c>.</summary>
public sealed class OrderOptions
{
    public const string Section = "Orders";

    /// <summary>How long a Charge can be paid for.</summary>
    public TimeSpan ChargeLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long the Reservation outlives its Charge, for a Pix already on its way.</summary>
    public TimeSpan ReservationMargin { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The expiry sweep inside the API (development); production runs it as a scheduled Job instead.</summary>
    public ExpirySweepOptions ExpirySweep { get; set; } = new();
}

/// <summary>Settings under <c>Orders:ExpirySweep</c>.</summary>
public sealed class ExpirySweepOptions
{
    /// <summary>
    /// Whether the API runs the sweep itself: on in development (appsettings.Development.json). Off by default, because
    /// in production the API scales to zero and a scheduled Job runs the sweep (ADR 0004); off in tests too.
    /// </summary>
    public bool Enabled { get; set; }

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);
}
