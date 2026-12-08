using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Services;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AuthenticationMapper
{
    [MapProperty(nameof(AccessTokenResult.Token), nameof(AuthenticationResponse.AccessToken))]
    [MapProperty(nameof(AccessTokenResult.ExpiresAt), nameof(AuthenticationResponse.AccessTokenExpiresAt))]
    internal static partial AuthenticationResponse ToAuthenticationResponse(
        AccessTokenResult token, AuthenticatedUserResponse user, string refreshToken, DateTimeOffset refreshTokenExpiresAt);

    internal static partial BrowserAuthenticationResponse ToBrowserResponse(AuthenticationResponse authentication);
}
