using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Groups.Common;

internal static class GroupErrors
{
    internal static readonly ApplicationError NotFound = new(
        "group_not_found",
        "The group was not found.",
        ApplicationErrorType.NOT_FOUND);

    internal static readonly ApplicationError Forbidden = new(
        "group_forbidden",
        "You are not allowed to perform this group action.",
        ApplicationErrorType.FORBIDDEN);

    internal static ApplicationResult<T> Failure<T>(
        string code,
        string message,
        ApplicationErrorType type) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, type));

    internal static ApplicationResult Failure(
        string code,
        string message,
        ApplicationErrorType type) =>
        ApplicationResult.Failure(new ApplicationError(code, message, type));
}
