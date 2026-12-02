using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Pages.Common;

internal static class PageErrors
{
    internal static ApplicationResult NotFound() => ApplicationResult.Failure(new ApplicationError("page_not_found", "The Page was not found.", ApplicationErrorType.NOT_FOUND));
    internal static ApplicationResult<T> NotFound<T>() => ApplicationResult<T>.Failure(new ApplicationError("page_not_found", "The Page was not found.", ApplicationErrorType.NOT_FOUND));
    internal static ApplicationResult Forbidden() => ApplicationResult.Failure(new ApplicationError(ErrorCode.FORBIDDEN, "You are not allowed to manage this Page.", ApplicationErrorType.FORBIDDEN));
    internal static ApplicationResult<T> Forbidden<T>() => ApplicationResult<T>.Failure(new ApplicationError(ErrorCode.FORBIDDEN, "You are not allowed to manage this Page.", ApplicationErrorType.FORBIDDEN));
    internal static ApplicationResult<T> Validation<T>(string code, string message) => ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));
    internal static ApplicationResult Validation(string code, string message) => ApplicationResult.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));
    internal static ApplicationResult<T> Conflict<T>(string code, string message) => ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.CONFLICT));
}
