using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Shared.Observability;

namespace Fookbase.Api.Shared.Common;

public sealed record ApiResponse<T>(
    bool Success,
    T? Data,
    ApiResponseError? Error,
    string RequestId
);

public sealed record ApiResponseError(
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? Details = null
);

public static class ApiResponse
{
    public static bool AppliesTo(HttpContext context) => context.Request.Path.StartsWithSegments("/api");

    public static ApiResponse<T> Success<T>(T data, HttpContext context) =>
        new(true, data, null, RequestCorrelation.GetId(context));

    public static ApiResponse<object?> Success(HttpContext context) => Success<object?>(null, context);

    public static ApiResponse<object?> Failure(
        string code, string message, HttpContext context, IReadOnlyDictionary<string, string[]>? details = null) =>
        new(false, null, new ApiResponseError(code, message, details), RequestCorrelation.GetId(context));

    internal static ErrorCode GetErrorCode(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => ErrorCode.INVALID_REQUEST,
        StatusCodes.Status401Unauthorized => ErrorCode.INVALID_ACCESS_TOKEN,
        StatusCodes.Status403Forbidden => ErrorCode.FORBIDDEN,
        StatusCodes.Status404NotFound => ErrorCode.NOT_FOUND,
        StatusCodes.Status405MethodNotAllowed => ErrorCode.METHOD_NOT_ALLOWED,
        StatusCodes.Status415UnsupportedMediaType => ErrorCode.UNSUPPORTED_MEDIA_TYPE,
        StatusCodes.Status429TooManyRequests => ErrorCode.RATE_LIMIT_EXCEEDED,
        StatusCodes.Status500InternalServerError => ErrorCode.INTERNAL_SERVER_ERROR,
        _ => ErrorCode.HTTP_ERROR
    };

    public static ApiResponse<object?> Failure(int statusCode, HttpContext context)
    {
        var errorCode = GetErrorCode(statusCode);
        return Failure(errorCode.Code, errorCode.Message, context);
    }
}
