using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.Services;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Controllers;

public static class ApiControllerExtensions
{
    /// <summary>The signed-in user's id, from the "sub" claim.</summary>
    public static int UserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("sub"), out var id) ? id : 0;

    /// <summary>The signed-in user's role, from the "role" claim.</summary>
    public static UserRole Role(this ClaimsPrincipal user) =>
        Enum.TryParse<UserRole>(user.FindFirstValue("role"), out var role)
            ? role
            : throw new InvalidOperationException("Token has no valid role claim.");

    /// <summary>Turns a service result into 200 OK or the matching problem response.</summary>
    public static ActionResult<T> ToActionResult<T>(this ControllerBase controller, ServiceResult<T> result)
    {
        if (result.IsSuccess)
            return result.Value!;

        return controller.ProblemFor(result);
    }

    public static ActionResult ProblemFor<T>(this ControllerBase controller, ServiceResult<T> result)
    {
        switch (result.Kind)
        {
            case ErrorKind.Invalid:
                var errors = new Dictionary<string, string[]>
                {
                    [result.Field ?? ""] = new[] { result.Error ?? "Invalid request." }
                };
                return controller.ValidationProblem(new ValidationProblemDetails(errors));
            case ErrorKind.NotFound:
                return controller.Problem(statusCode: StatusCodes.Status404NotFound, title: result.Error);
            case ErrorKind.Conflict:
                return controller.Problem(statusCode: StatusCodes.Status409Conflict, title: result.Error);
            default:
                return controller.Problem(statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
