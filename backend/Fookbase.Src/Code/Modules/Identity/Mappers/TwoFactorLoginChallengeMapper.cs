using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class TwoFactorLoginChallengeMapper
{
    internal static TwoFactorChallengeResponse ToTwoFactorResponse(TwoFactorLoginChallenge challenge) =>
        MapTwoFactorResponse(challenge, challenge.Id.ToString("N"), twoFactorRequired: true);

    private static partial TwoFactorChallengeResponse MapTwoFactorResponse(
        TwoFactorLoginChallenge source, string challenge, bool twoFactorRequired);
}
