using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Shared.ErrorHandling;

public sealed class BusinessException(ApplicationError error, Exception? innerException = null)
    : Exception(error.Message, innerException)
{
    public BusinessException(
        ErrorCode errorCode,
        IReadOnlyDictionary<string, string[]>? details = null,
        Exception? innerException = null)
        : this(new ApplicationError(errorCode, details), innerException)
    {
    }

    public ApplicationError Error { get; } = error;
}
