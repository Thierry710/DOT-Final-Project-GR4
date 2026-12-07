using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Controllers;

/// <summary>Account management. Admins only.</summary>
[ApiController]
[Route("api/users")]
[Authorize(Policy = "AdminOnly")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
public class UsersController : ControllerBase
{
    private readonly IUserService _users;

    public UsersController(IUserService users) => _users = users;

    /// <summary>Lists accounts alphabetically by username.</summary>
    /// <param name="role">Only accounts with this role.</param>
    /// <param name="isActive">Only active (true) or deactivated (false) accounts.</param>
    /// <param name="page">Page number, starting at 1.</param>
    /// <param name="pageSize">Items per page, 1 to 100.</param>
    /// <param name="ct">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<UserAdminDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<UserAdminDto>>> List(
        [FromQuery] UserRole? role, [FromQuery] bool? isActive, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        await _users.ListAsync(role, isActive, page, pageSize, ct);

    /// <summary>Gets one account.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserAdminDto>> Get(int id, CancellationToken ct) =>
        this.ToActionResult(await _users.GetAsync(id, ct));

    /// <summary>Creates an account, including Client accounts.</summary>
    /// <response code="409">The username is already taken.</response>
    [HttpPost]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<UserAdminDto>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var result = await _users.CreateAsync(User.UserId(), request, ct);
        if (!result.IsSuccess) return this.ProblemFor(result);

        return CreatedAtAction(nameof(Get), new { id = result.Value!.UserId }, result.Value);
    }

    /// <summary>Changes an account's role. You cannot change your own.</summary>
    [HttpPut("{id:int}/role")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserAdminDto>> ChangeRole(int id, ChangeRoleRequest request, CancellationToken ct) =>
        this.ToActionResult(await _users.ChangeRoleAsync(User.UserId(), id, request, ct));

    /// <summary>Deactivates an account. It stops working immediately. You cannot deactivate yourself.</summary>
    [HttpPost("{id:int}/deactivate")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserAdminDto>> Deactivate(int id, CancellationToken ct) =>
        this.ToActionResult(await _users.SetActiveAsync(User.UserId(), id, false, ct));

    /// <summary>Re-activates a deactivated account.</summary>
    [HttpPost("{id:int}/activate")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserAdminDto>> Activate(int id, CancellationToken ct) =>
        this.ToActionResult(await _users.SetActiveAsync(User.UserId(), id, true, ct));

    /// <summary>
    /// Sets a new random temporary password and returns it once - it is never stored or shown
    /// again. Share it with the account holder in person or over a secure channel.
    /// </summary>
    [HttpPost("{id:int}/reset-password")]
    [ProducesResponseType(typeof(ResetPasswordResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ResetPasswordResponse>> ResetPassword(int id, CancellationToken ct)
    {
        var result = await _users.ResetPasswordAsync(User.UserId(), id, ct);
        if (!result.IsSuccess) return this.ProblemFor(result);

        return new ResetPasswordResponse(result.Value!);
    }

    /// <summary>Clears a lockout so the account can sign in again immediately.</summary>
    /// <response code="409">The account is not currently locked out.</response>
    [HttpPost("{id:int}/unlock")]
    [ProducesResponseType(typeof(UserAdminDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserAdminDto>> Unlock(int id, CancellationToken ct) =>
        this.ToActionResult(await _users.UnlockAsync(User.UserId(), id, ct));
}
