namespace TicketGate.Application.Orders;

/// <summary>Settings under <c>Orders</c>.</summary>
public sealed class OrderOptions
{
    public const string Section = "Orders";

    /// <summary>How long a Charge can be paid for.</summary>
    public TimeSpan ChargeLifetime { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>How long the Reservation outlives its Charge, for a Pix already on its way.</summary>
    public TimeSpan ReservationMargin { get; set; } = TimeSpan.FromMinutes(2);
}
