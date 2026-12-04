using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Projections;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Profile.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class UserProfileMapper
{
    internal static partial UserProfileResponse ToProfileResponse(UserProfileProjection profile);

    internal static BirthdayFriendResponse ToBirthdayFriendResponse(BirthdayCandidate candidate) =>
        MapBirthdayFriendResponse(
            candidate,
            birthday: ToBirthdayResponse(candidate.DateOfBirth));

    private static partial BirthdayFriendResponse MapBirthdayFriendResponse(
        BirthdayCandidate candidate,
        BirthdayResponse birthday);

    private static BirthdayResponse ToBirthdayResponse(DateOnly birthDate) =>
        new(birthDate.Month, birthDate.Day);
}
