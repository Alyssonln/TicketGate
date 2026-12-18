using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Admin;
using TicketGate.Domain.Orders;

namespace TicketGate.Api.Admin;

/// <summary>Every Buyer's Orders, for the Administrator: find one, and see everything that happened to it.</summary>
[ApiController]
[Route("api/admin/orders")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminOrdersController(
    IQueryHandler<ListAdminOrdersQuery, IReadOnlyList<AdminOrderListItem>> listOrders,
    IQueryHandler<GetAdminOrderQuery, AdminOrderDetails?> getOrder) : ControllerBase
{
    /// <summary>
    /// The newest Orders (at most 100), narrowed by Event, by status as the Order reads now (one past its Reservation
    /// is Expired) and by part of the code, ignoring case.
    /// </summary>
    /// <response code="400">The status is not one an Order has.</response>
    [HttpGet(Name = "ListAdminOrders")]
    [ProducesResponseType<IReadOnlyList<AdminOrderListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IReadOnlyList<AdminOrderListItem>> List(
        Guid? eventId, OrderStatus? status, string? code, CancellationToken cancellationToken) =>
        await listOrders.HandleAsync(
            new ListAdminOrdersQuery(new AdminOrderFilter(eventId, status, code)), cancellationToken);

    /// <summary>
    /// Any Buyer's Order, with its timeline: placed, Charge issued, each Pix heard of (repeats ignored included),
    /// paid / expired / given up, Tickets issued, Devoluções and the Administrators' actions, oldest first.
    /// </summary>
    /// <response code="404">There is no Order with this id.</response>
    [HttpGet("{id:guid}", Name = "GetAdminOrder")]
    [ProducesResponseType<AdminOrderDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<AdminOrderDetails>> Get(Guid id, CancellationToken cancellationToken)
    {
        var order = await getOrder.HandleAsync(new GetAdminOrderQuery(id), cancellationToken);
        return order is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Pedido não encontrado.")
            : order;
    }
}
