using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class RegistrationChallengeMapper
{
    [MapProperty(nameof(RegistrationChallenge.Id), nameof(RegistrationChallengeResponse.ChallengeId))]
    [MapProperty(nameof(RegistrationChallenge.NextResendAllowedAtUtc), nameof(RegistrationChallengeResponse.ResendAvailableAtUtc))]
    internal static partial RegistrationChallengeResponse ToRegistrationResponse(RegistrationChallenge challenge);
}
