using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;

namespace TicketGate.Api.Orders;

/// <summary>A Buyer's Orders: placing one reserves the Tickets and issues the Pix Charge.</summary>
[ApiController]
[Route("api/orders")]
[Authorize(Policy = Policies.Buyer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class OrdersController(
    ICommandHandler<PlaceOrderCommand, Result<PlacedOrder>> placeOrder,
    IQueryHandler<GetOrderQuery, OrderDetails?> getOrder,
    ICommandHandler<CancelOrderCommand, Result<OrderDetails>> cancelOrder) : ControllerBase
{
    /// <summary>
    /// Places an Order: its Tickets are reserved until it expires and a Pix Charge is issued. Sending the same
    /// <c>Idempotency-Key</c> again, or ordering while an Order for the Event awaits payment, returns that Order (200).
    /// </summary>
    /// <param name="request">The Event and the Ticket Types with their quantities.</param>
    /// <param name="idempotencyKey">The client's id for this attempt (e.g. a UUID): a retry with it never orders twice.</param>
    /// <param name="cancellationToken">Aborts the request when the client goes away.</param>
    /// <response code="201">The Order was placed.</response>
    /// <response code="200">An existing Order: the same request again, or the one already awaiting payment.</response>
    /// <response code="404">No published Event has this id.</response>
    /// <response code="409">Sales are not open (SalesNotOpen, SalesClosed), or there are not enough Tickets (StockUnavailable, with what is left in <c>remaining</c>).</response>
    /// <response code="422">Over the purchase limit (PurchaseLimitExceeded, with how many can still be bought in <c>canStillBuy</c>).</response>
    /// <response code="503">The Pix provider is down (PaymentUnavailable); nothing was kept.</response>
    [HttpPost(Name = "PlaceOrder")]
    [ProducesResponseType<OrderDetails>(StatusCodes.Status201Created)]
    [ProducesResponseType<OrderDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<OrderDetails>> Place(
        PlaceOrderRequest request,
        [FromHeader(Name = "Idempotency-Key"), MaxLength(100)] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var placed = await placeOrder.HandleAsync(
            new PlaceOrderCommand(
                request.EventId,
                [.. request.Items.Select(i => new PlaceOrderItem(i.TicketTypeId, i.Quantity))],
                string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim()),
            cancellationToken);

        if (!placed.IsSuccess)
        {
            return this.ToProblem(placed.Failure!);
        }

        var order = placed.Value.Order;
        return placed.Value.IsNew ? CreatedAtRoute("GetOrder", new { id = order.Id }, order) : Ok(order);
    }

    /// <summary>One of the signed-in Buyer's Orders, with its Pix Charge.</summary>
    /// <response code="404">No Order of this Buyer has this id (another Buyer's included).</response>
    [HttpGet("{id:guid}", Name = "GetOrder")]
    [ProducesResponseType<OrderDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<OrderDetails>> Get(Guid id, CancellationToken cancellationToken)
    {
        var order = await getOrder.HandleAsync(new GetOrderQuery(id), cancellationToken);
        return order is null ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Pedido não encontrado.") : order;
    }

    /// <summary>Gives up an Order awaiting payment: its Tickets go back on sale and its Pix can no longer be paid.</summary>
    /// <response code="404">No Order of this Buyer has this id.</response>
    /// <response code="409">The Order is no longer awaiting payment (paid, expired or already cancelled).</response>
    [HttpPost("{id:guid}/cancel", Name = "CancelOrder")]
    [ProducesResponseType<OrderDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<OrderDetails>> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var cancelled = await cancelOrder.HandleAsync(new CancelOrderCommand(id), cancellationToken);
        return cancelled.IsSuccess ? cancelled.Value : this.ToProblem(cancelled.Failure!);
    }
}
