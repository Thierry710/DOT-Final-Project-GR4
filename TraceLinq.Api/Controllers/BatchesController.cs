using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Controllers;

/// <summary>
/// Batch lifecycle: Harvested, Processed, InTransit, Received, Sorting, Passed or Failed,
/// Packed, Stored, Exported, Delivered. Each step is limited to one role and is checked against the
/// workflow on every request.
/// </summary>
[ApiController]
[Route("api/batches")]
[Authorize(Policy = "Staff")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
public class BatchesController : ControllerBase
{
    private readonly IBatchService _batches;

    public BatchesController(IBatchService batches) => _batches = batches;

    /// <summary>Lists batches, newest first. Producers only see their own.</summary>
    /// <param name="status">Only batches with this status.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1 to 100.</param>
    /// <param name="ct">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BatchSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<BatchSummaryDto>>> List(
        [FromQuery] BatchStatus? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        await _batches.ListAsync(User.UserId(), User.Role(), status, page, pageSize, ct);

    /// <summary>Gets one batch with its processing, inspection, storage and stage history.</summary>
    /// <response code="404">No such batch, or it belongs to another producer.</response>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BatchDetailDto>> Get(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.GetAsync(id, User.UserId(), User.Role(), ct));

    /// <summary>Registers a new batch with status Harvested. Producers only.</summary>
    [HttpPost]
    [Authorize(Policy = "ProducerOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BatchDetailDto>> Register(RegisterBatchRequest request, CancellationToken ct)
    {
        var result = await _batches.RegisterAsync(User.UserId(), request, ct);
        if (!result.IsSuccess) return this.ProblemFor(result);

        return CreatedAtAction(nameof(Get), new { id = result.Value!.BatchId }, result.Value);
    }

    /// <summary>Records processing: Harvested becomes Processed. The owning producer only.</summary>
    /// <response code="409">The batch is not in the Harvested status.</response>
    [HttpPost("{id}/processing")]
    [Authorize(Policy = "ProducerOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Process(string id, ProcessBatchRequest request, CancellationToken ct) =>
        this.ToActionResult(await _batches.ProcessAsync(id, User.UserId(), request, ct));

    /// <summary>Sends a batch in transit: Processed becomes InTransit. Refused if moisture is out of range.</summary>
    /// <response code="409">The batch is not Processed, or its moisture reading is out of range.</response>
    [HttpPost("{id}/transit")]
    [Authorize(Policy = "ProducerOrWarehouse")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> StartTransit(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.StartTransitAsync(id, User.UserId(), User.Role(), ct));

    /// <summary>Receives a batch that was in transit: InTransit becomes Received. Warehouse staff only.</summary>
    [HttpPost("{id}/receive")]
    [Authorize(Policy = "WarehouseOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Receive(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.ReceiveAsync(id, User.UserId(), ct));

    /// <summary>Starts sorting: Received becomes Sorting. Inspectors only.</summary>
    [HttpPost("{id}/sorting")]
    [Authorize(Policy = "InspectorOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> StartSorting(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.StartSortingAsync(id, User.UserId(), ct));

    /// <summary>Records the quality check: Sorting becomes Passed or Failed. Inspectors only.</summary>
    /// <response code="409">The batch is not in the Sorting status.</response>
    [HttpPost("{id}/inspection")]
    [Authorize(Policy = "InspectorOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Inspect(string id, InspectBatchRequest request, CancellationToken ct) =>
        this.ToActionResult(await _batches.InspectAsync(id, User.UserId(), request, ct));

    /// <summary>Packs a batch that passed inspection: Passed becomes Packed. Warehouse staff only.</summary>
    [HttpPost("{id}/pack")]
    [Authorize(Policy = "WarehouseOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Pack(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.PackAsync(id, User.UserId(), ct));

    /// <summary>Stores a packed batch in a location: Packed becomes Stored. Warehouse staff only.</summary>
    [HttpPost("{id}/store")]
    [Authorize(Policy = "WarehouseOnly")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Store(string id, StoreBatchRequest request, CancellationToken ct) =>
        this.ToActionResult(await _batches.StoreAsync(id, User.UserId(), request, ct));

    /// <summary>Exports a stored batch: Stored becomes Exported. Warehouse staff or admins.</summary>
    [HttpPost("{id}/export")]
    [Authorize(Policy = "WarehouseOrAdmin")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Export(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.ExportAsync(id, User.UserId(), ct));

    /// <summary>
    /// Confirms a batch arrived: Exported becomes Delivered. Warehouse staff or admins. The order's
    /// client can confirm the same thing with <c>POST /api/orders/{id}/batches/{batchId}/delivery</c>.
    /// </summary>
    /// <response code="409">The batch has not been exported yet, or was already delivered.</response>
    [HttpPost("{id}/deliver")]
    [Authorize(Policy = "WarehouseOrAdmin")]
    [ProducesResponseType(typeof(BatchDetailDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchDetailDto>> Deliver(string id, CancellationToken ct) =>
        this.ToActionResult(await _batches.DeliverAsync(id, User.UserId(), ct));
}

