using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Events.Common;

internal static class EventErrors
{
    internal static ApplicationResult<T> Bad<T>(
        string code,
        string message,
        ApplicationErrorType type = ApplicationErrorType.VALIDATION) =>
        ApplicationResult<T>.Failure(new(
            code,
            message,
            type));

    internal static ApplicationResult<T> NotFound<T>() => Bad<T>(
        "event_not_found",
        "The event was not found.",
        ApplicationErrorType.NOT_FOUND);

    internal static ApplicationResult NotFound() => ApplicationResult.Failure(new(
        "event_not_found",
        "The event was not found.",
        ApplicationErrorType.NOT_FOUND));

    internal static ApplicationResult<T> Forbidden<T>() => Bad<T>(
        "event_forbidden",
        "You are not allowed to manage this event.",
        ApplicationErrorType.FORBIDDEN);

    internal static ApplicationResult Forbidden() => ApplicationResult.Failure(new(
        "event_forbidden",
        "You are not allowed to manage this event.",
        ApplicationErrorType.FORBIDDEN));
}
