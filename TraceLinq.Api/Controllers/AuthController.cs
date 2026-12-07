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
    private readonly ITwoFactorService _twoFactor;
    /// <summary>Name of the httpOnly cookie that carries the refresh token.</summary>
    public const string RefreshCookie = "refresh_token";

    private readonly AppDbContext _db;

    public AuthController(IAuthService auth, ITwoFactorService twoFactor, AppDbContext db)
    {
        _auth = auth;
        _twoFactor = twoFactor;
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

        // A pending two-factor challenge gets no cookie yet - only POST /api/auth/login/2fa issues one.
        if (!result.Login.RequiresTwoFactor)
            SetRefreshCookie(result);
        return result.Login;
    }

    /// <summary>Finishes a login that needed a second factor: the ticket from <c>login</c>, plus the current code.</summary>
    /// <response code="200">The code was right: the same body <c>login</c> returns for a one-step login.</response>
    /// <response code="401">The ticket is unknown or expired, or the code is wrong. Either way, sign in again.</response>
    [HttpPost("login/2fa")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> LoginTwoFactor(TwoFactorLoginRequest request, CancellationToken ct)
    {
        var result = await _auth.CompleteTwoFactorAsync(request.MfaToken ?? "", request.Code, ct);
        if (result is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "That code is wrong or has expired. Please sign in again.");

        SetRefreshCookie(result);
        return result.Login;
    }

    /// <summary>Starts (or restarts) two-factor enrolment: a new secret to scan as a QR code or enter by hand.</summary>
    [HttpPost("2fa/setup")]
    [Authorize]
    [ProducesResponseType(typeof(TwoFactorSetupDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TwoFactorSetupDto>> SetupTwoFactor(CancellationToken ct) =>
        this.ToActionResult(await _twoFactor.SetupAsync(User.UserId(), ct));

    /// <summary>Confirms enrolment with a code from the authenticator app, turning two-factor on.</summary>
    [HttpPost("2fa/enable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> EnableTwoFactor(TwoFactorCodeRequest request, CancellationToken ct)
    {
        var result = await _twoFactor.EnableAsync(User.UserId(), request.Code, ct);
        return result.IsSuccess ? NoContent() : this.ProblemFor(result);
    }

    /// <summary>Turns two-factor off. Needs the current password (not a code), so a lost device cannot lock anyone out.</summary>
    [HttpPost("2fa/disable")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> DisableTwoFactor(TwoFactorDisableRequest request, CancellationToken ct)
    {
        var result = await _twoFactor.DisableAsync(User.UserId(), request.Password, ct);
        return result.IsSuccess ? NoContent() : this.ProblemFor(result);
    }

    /// <summary>
    /// Gets a new access token using the refresh cookie set at login. The cookie is swapped for a new
    /// one, so each refresh token works once.
    /// </summary>
    /// <response code="200">A new access token (and a new refresh cookie).</response>
    /// <response code="401">No cookie, or the token is unknown, expired or already used.</response>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Refresh(CancellationToken ct)
    {
        var token = Request.Cookies[RefreshCookie];
        var result = string.IsNullOrEmpty(token) ? null : await _auth.RefreshAsync(token, ct);
        if (result is null)
        {
            Response.Cookies.Delete(RefreshCookie, CookieOptions());
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Please sign in again.");
        }

        SetRefreshCookie(result);
        return result.Login;
    }

    /// <summary>Ends the session: the refresh token stops working and the cookie is cleared.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await _auth.LogoutAsync(Request.Cookies[RefreshCookie], ct);
        Response.Cookies.Delete(RefreshCookie, CookieOptions());
        return NoContent();
    }

    /// <summary>
    /// Changes the signed-in user's own password. Every refresh token is revoked, this device's
    /// included: the current access token keeps working until it expires (15 minutes), then the
    /// user must sign in again with the new password. The client should sign the user out right away.
    /// A wrong current password counts toward the same lockout as a wrong login password, and the
    /// endpoint is rate limited.
    /// </summary>
    /// <response code="400">The current password is wrong, the account is locked, or the new password does not meet the rules.</response>
    /// <response code="429">Too many attempts from this address. See the Retry-After header.</response>
    [HttpPost("change-password")]
    [Authorize]
    [AllowWhilePasswordChangeRequired]
    [EnableRateLimiting(RateLimitPolicies.ChangePassword)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var result = await _auth.ChangePasswordAsync(User.UserId(), request.CurrentPassword, request.NewPassword, ct);
        if (!result.IsSuccess) return this.ProblemFor(result);

        Response.Cookies.Delete(RefreshCookie, CookieOptions());
        return NoContent();
    }

    /// <summary>Returns the user the access token belongs to.</summary>
    /// <response code="200">The current user.</response>
    /// <response code="401">Missing, invalid or expired token, or the account was deactivated.</response>
    [HttpGet("me")]
    [Authorize]
    [AllowWhilePasswordChangeRequired]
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

    // The refresh token never appears in a response body: only in this cookie, which scripts on the
    // page cannot read (HttpOnly) and which is only sent to /api/auth (Path) and same-site requests (Strict).
    // Secure follows the request, so it is on over HTTPS and still works for plain http on localhost.
    private CookieOptions CookieOptions(DateTime? expires = null) => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth",
        Expires = expires is null ? null : new DateTimeOffset(expires.Value)
    };

    private void SetRefreshCookie(AuthResult result) =>
        Response.Cookies.Append(RefreshCookie, result.RefreshToken, CookieOptions(result.RefreshExpiresAt));
}
