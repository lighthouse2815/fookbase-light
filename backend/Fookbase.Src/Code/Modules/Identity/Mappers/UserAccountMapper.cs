using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.AspNetCore.Identity;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class UserAccountMapper
{
    [MapPropertyFromSource(nameof(AuthenticatedUserResponse.Username), Use = nameof(GetUsername))]
    internal static partial AuthenticatedUserResponse ToUserResponse(User user, IReadOnlyList<string> roles);

    internal static partial SecurityStateResponse ToSecurityStateResponse(
        User user, int recoveryCodesRemaining, int activeSessionCount, bool hasPassword);

    internal static IReadOnlyDictionary<string, string[]> ToIdentityErrors(IdentityResult result) =>
        result.Errors
            .GroupBy(error => error.Code, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Description).ToArray(),
                StringComparer.Ordinal);

    private static string GetUsername(User user) => user.UserName!;
}
