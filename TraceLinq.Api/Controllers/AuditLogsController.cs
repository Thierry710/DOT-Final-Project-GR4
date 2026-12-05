using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;

namespace TraceLinq.Api.Controllers;

/// <summary>
/// The security and admin trail (logins, role changes, rejected batches). Admins only. This is
/// separate from a batch's stage timeline, so a client-facing view can never show it.
/// </summary>
[ApiController]
[Route("api/audit-logs")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class AuditLogsController : ControllerBase
{
    private readonly IUserService _users;

    public AuditLogsController(IUserService users) => _users = users;

    /// <summary>Lists audit entries, newest first.</summary>
    /// <param name="userId">Only entries made by this user.</param>
    /// <param name="batchId">Only entries about this batch.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1 to 100.</param>
    /// <param name="ct">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List(
        [FromQuery] int? userId, [FromQuery] string? batchId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        await _users.ListAuditLogsAsync(userId, batchId, page, pageSize, ct);
}
