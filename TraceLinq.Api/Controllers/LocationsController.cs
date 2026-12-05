using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;

namespace TraceLinq.Api.Controllers;

/// <summary>Storage locations a batch can be received into.</summary>
[ApiController]
[Route("api/locations")]
[Authorize(Policy = "Staff")]
[Produces("application/json")]
public class LocationsController : ControllerBase
{
    private readonly IBatchService _batches;

    public LocationsController(IBatchService batches) => _batches = batches;

    /// <summary>Lists all storage locations, alphabetically.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<LocationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<LocationDto>>> List(CancellationToken ct) =>
        Ok(await _batches.GetLocationsAsync(ct));
}
