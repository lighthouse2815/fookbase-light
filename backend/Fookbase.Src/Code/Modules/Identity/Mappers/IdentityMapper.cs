using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Services;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class IdentityMapper
{
    [MapPropertyFromSource(nameof(AuthenticatedUserResponse.Username), Use = nameof(GetUsername))]
    internal static partial AuthenticatedUserResponse ToUserResponse(User user, IReadOnlyList<string> roles);

    [MapProperty(nameof(AccessTokenResult.Token), nameof(AuthenticationResponse.AccessToken))]
    [MapProperty(nameof(AccessTokenResult.ExpiresAt), nameof(AuthenticationResponse.AccessTokenExpiresAt))]
    internal static partial AuthenticationResponse ToAuthenticationResponse(
        AccessTokenResult token, AuthenticatedUserResponse user, string refreshToken, DateTimeOffset refreshTokenExpiresAt);

    internal static partial SecurityStateResponse ToSecurityStateResponse(
        User user, int recoveryCodesRemaining, int activeSessionCount, bool hasPassword);

    internal static partial BrowserAuthenticationResponse ToBrowserResponse(AuthenticationResponse authentication);

    [MapProperty(nameof(RegistrationChallenge.Id), nameof(RegistrationChallengeResponse.ChallengeId))]
    [MapProperty(nameof(RegistrationChallenge.NextResendAllowedAtUtc), nameof(RegistrationChallengeResponse.ResendAvailableAtUtc))]
    internal static partial RegistrationChallengeResponse ToRegistrationResponse(RegistrationChallenge challenge);

    internal static TwoFactorChallengeResponse ToTwoFactorResponse(TwoFactorLoginChallenge challenge) =>
        MapTwoFactorResponse(challenge, challenge.Id.ToString("N"), twoFactorRequired: true);

    private static partial TwoFactorChallengeResponse MapTwoFactorResponse(
        TwoFactorLoginChallenge source, string challenge, bool twoFactorRequired);

    private static string GetUsername(User user) => user.UserName!;
}
