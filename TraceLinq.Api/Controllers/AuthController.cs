using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TraceLinq.Api.Options;
using TraceLinq.Api.DTOs;
using TraceLinq.Api.Services;
using TraceLinq.Data;

namespace TraceLinq.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _auth;
    private readonly AppDbContext _db;

    public AuthController(IAuthService auth, AppDbContext db)
    {
        _auth = auth;
        _db = db;
    }

    /// <summary>Exchanges a username and password for an access token.</summary>
    /// <response code="200">Login succeeded.</response>
    /// <response code="401">Wrong username or password, or the account is inactive.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await _auth.LoginAsync(request.Username, request.Password, ct);
        if (result is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid username or password.");

        return result;
    }

    /// <summary>Returns the user the access token belongs to.</summary>
    /// <response code="200">The current user.</response>
    /// <response code="401">Missing, invalid or expired token, or the account was deactivated.</response>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct)
    {
        var sub = User.FindFirstValue("sub");
        if (!int.TryParse(sub, out var id))
            return Unauthorized();

        // Re-read the user so a deactivated account stops working before its token expires.
        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.UserId == id && u.IsActive, ct);
        return user is null ? Unauthorized() : AuthService.ToDto(user);
    }
}
