using Fookbase.Api.Shared.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Identity.Common;

internal static class IdentityHttpHelpers
{
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        principal.GetUserIdOrNull() ?? throw new BusinessException(new ApplicationError(
            ErrorCode.INVALID_ACCESS_TOKEN,
            ErrorCode.INVALID_ACCESS_TOKEN.Message,
            ApplicationErrorType.UNAUTHORIZED));

    public static Guid? GetUserIdOrNull(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ? userId : null;
}
