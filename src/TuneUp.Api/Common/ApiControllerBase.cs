using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using TuneUp.Application.Common;

namespace TuneUp.Api.Common;

[ApiController]
[Route("api/[controller]")]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>The authenticated user's id, from the token's "sub" claim. Only valid on [Authorize] endpoints.</summary>
    protected Guid CurrentUserId =>
        Guid.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : throw new InvalidOperationException("Authenticated user has no valid 'sub' claim.");

    /// <summary>Turns a business error into a standard RFC 9457 problem response with the matching status code.</summary>
    protected ObjectResult ToProblem(Error error)
    {
        var statusCode = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };

        var problem = Problem(statusCode: statusCode, title: error.Message);
        if (problem.Value is ProblemDetails details)
        {
            details.Extensions["code"] = error.Code;
        }

        return problem;
    }
}
