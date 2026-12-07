using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace TraceLinq.Api.Services;

/// <summary>
/// Marks an [Authorize] action as reachable even while the signed-in user's access token carries
/// the "pwd_change" claim. Only what changing the password itself needs should carry this.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class AllowWhilePasswordChangeRequiredAttribute : Attribute
{
}

/// <summary>
/// A token issued for an account with MustChangePassword set can only reach the few actions
/// marked <see cref="AllowWhilePasswordChangeRequiredAttribute"/>; everything else gets 403 until
/// the password is changed, so this is enforced for every client (not just the official frontend),
/// not just suggested by it.
/// </summary>
public class MustChangePasswordFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        var blocked = user.Identity?.IsAuthenticated == true
            && user.HasClaim("pwd_change", "1")
            && !context.ActionDescriptor.EndpointMetadata.OfType<AllowWhilePasswordChangeRequiredAttribute>().Any();

        if (blocked)
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "You must change your password before continuing."
            })
            { StatusCode = StatusCodes.Status403Forbidden };
            return;
        }

        await next();
    }
}
