using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Options;
using TraceLinq.Api.Services;

namespace TraceLinq.Api.Controllers;

/// <summary>Public lookup used by the QR code on a batch label. No login needed.</summary>
[ApiController]
[Route("api/trace")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicTrace)]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status429TooManyRequests)]
public class TraceController : ControllerBase
{
    private readonly IBatchService _batches;

    public TraceController(IBatchService batches) => _batches = batches;

    /// <summary>Returns a batch's public history (no staff names or remarks).</summary>
    /// <response code="404">No batch with that id.</response>
    [HttpGet("{batchId}")]
    [ProducesResponseType(typeof(PublicTraceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicTraceDto>> Get(string batchId, CancellationToken ct)
    {
        var trace = await _batches.TraceAsync(batchId, ct);
        return trace is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Batch not found.")
            : trace;
    }
}
