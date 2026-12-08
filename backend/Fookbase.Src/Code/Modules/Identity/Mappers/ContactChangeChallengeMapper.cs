using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Identity.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ContactChangeChallengeMapper
{
    internal static ContactChangeResponse ToContactChangeResponse(
        ContactChangeChallenge challenge, ContactKind recipientKind) =>
        MapContactChangeResponse(
            challenge,
            recipientKind == ContactKind.EMAIL ? "email" : "sms",
            !challenge.CurrentContactVerified);

    private static partial ContactChangeResponse MapContactChangeResponse(
        ContactChangeChallenge challenge, string verificationChannel, bool requiresCurrentVerification);
}
