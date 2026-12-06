using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Shared.Common;

internal static class ApplicationResultExtensions
{
    public static IResult ToHttpResult(this ApplicationError error) => Results.Problem(error.ToProblemDetails());

    public static ProblemDetails ToProblemDetails(this ApplicationError error)
    {
        var problem = new ProblemDetails
        {
            Status = error.ToStatusCode(),
            Title = error.Type.ToApiName(),
            Detail = error.Message
        };

        problem.Extensions["code"] = error.Code;
        if (error.Details is not null)
        {
            problem.Extensions["errors"] = error.Details;
        }

        return problem;
    }

    public static int ToStatusCode(this ApplicationError error) => error.Type switch
    {
        ApplicationErrorType.VALIDATION => StatusCodes.Status400BadRequest,
        ApplicationErrorType.UNAUTHORIZED => StatusCodes.Status401Unauthorized,
        ApplicationErrorType.FORBIDDEN => StatusCodes.Status403Forbidden,
        ApplicationErrorType.NOT_FOUND => StatusCodes.Status404NotFound,
        ApplicationErrorType.METHOD_NOT_ALLOWED => StatusCodes.Status405MethodNotAllowed,
        ApplicationErrorType.CONFLICT => StatusCodes.Status409Conflict,
        ApplicationErrorType.UNSUPPORTED_MEDIA_TYPE => StatusCodes.Status415UnsupportedMediaType,
        ApplicationErrorType.TOO_MANY_REQUESTS => StatusCodes.Status429TooManyRequests,
        ApplicationErrorType.BAD_GATEWAY => StatusCodes.Status502BadGateway,
        ApplicationErrorType.SERVICE_UNAVAILABLE => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError
    };
}
