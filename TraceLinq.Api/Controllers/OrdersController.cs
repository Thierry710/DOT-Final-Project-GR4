using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Controllers;

/// <summary>
/// Orders. A client places an order and watches its batches progress; staff can see every order.
/// A client only ever reaches their own orders.
/// </summary>
[ApiController]
[Route("api/orders")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orders;

    public OrdersController(IOrderService orders) => _orders = orders;

    /// <summary>Lists orders, newest first. Clients only see their own.</summary>
    /// <param name="status">Only orders with this status.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1 to 100.</param>
    /// <param name="ct">Cancels the request.</param>
    [HttpGet]
    [Authorize(Policy = "OrdersReaders")]
    [ProducesResponseType(typeof(PagedResult<OrderSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<OrderSummaryDto>>> List(
        [FromQuery] OrderStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        await _orders.ListAsync(User.UserId(), User.Role(), status, page, pageSize, ct);

    /// <summary>Gets one order with the progress and timeline of each of its batches.</summary>
    /// <response code="404">No such order, or it belongs to another client.</response>
    [HttpGet("{id:int}")]
    [Authorize(Policy = "OrdersReaders")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderDetailDto>> Get(int id, CancellationToken ct) =>
        this.ToActionResult(await _orders.GetAsync(id, User.UserId(), User.Role(), ct));

    /// <summary>Places a new order with status Open. Clients only.</summary>
    [HttpPost]
    [Authorize(Policy = "ClientOnly")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<OrderDetailDto>> Create(CreateOrderRequest request, CancellationToken ct)
    {
        var result = await _orders.CreateAsync(User.UserId(), request, ct);
        if (!result.IsSuccess) return this.ProblemFor(result);

        return CreatedAtAction(nameof(Get), new { id = result.Value!.OrderId }, result.Value);
    }

    /// <summary>
    /// Cancels an order that has no batches yet, or one where every batch has failed. The client
    /// who owns it, or an admin.
    /// </summary>
    /// <response code="409">The order is not Open, and is not Fulfilling with every batch Failed.</response>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = "ClientOrAdmin")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderDetailDto>> Cancel(int id, CancellationToken ct) =>
        this.ToActionResult(await _orders.CancelAsync(id, User.UserId(), User.Role(), ct));

    /// <summary>Confirms a batch arrived: Exported becomes Delivered. The client who owns the order, or an admin.</summary>
    /// <response code="404">No such order or batch, or the order belongs to another client.</response>
    /// <response code="409">The batch has not been exported yet, or was already delivered.</response>
    [HttpPost("{id:int}/batches/{batchId}/delivery")]
    [Authorize(Policy = "ClientOrAdmin")]
    [ProducesResponseType(typeof(OrderDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderDetailDto>> ConfirmDelivery(int id, string batchId, CancellationToken ct) =>
        this.ToActionResult(await _orders.ConfirmDeliveryAsync(id, batchId, User.UserId(), User.Role(), ct));
}
