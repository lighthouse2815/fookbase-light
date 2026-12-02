using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Shared.ErrorHandling;

public sealed class BusinessException(ApplicationError error) : Exception(error.Message)
{
    public BusinessException(ErrorCode errorCode, IReadOnlyDictionary<string, string[]>? details = null)
        : this(new ApplicationError(errorCode, details))
    {
    }

    public ApplicationError Error { get; } = error;
}
