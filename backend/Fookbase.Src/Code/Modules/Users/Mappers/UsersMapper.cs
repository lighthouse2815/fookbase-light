using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Modules.Users.Domain.Enums;
using Fookbase.Api.Modules.Users.DTOs.Responses;
using Fookbase.Api.Modules.Users.Entities;
using Fookbase.Api.Modules.Users.Repositories;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Users.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target, EnumNamingStrategy = EnumNamingStrategy.CamelCase)]
internal static partial class UsersMapper
{
    internal static UserProfileResponse ToProfileResponse(
        UserProfileRepository.UserProfileProjection profile,
        Guid? viewerUserId)
    {
        var isOwner = viewerUserId == profile.UserId;
        var canViewBirthday = isOwner || viewerUserId is not null &&
            (profile.BirthdayVisibility == BirthdayVisibility.PUBLIC ||
             profile.BirthdayVisibility == BirthdayVisibility.FRIENDS && profile.FriendshipState == "friends");

        return MapProfileResponse(
            profile,
            username: PublicProfileHandle.From(profile.Username),
            avatarUrl: UserProfileRoutes.AvatarUrl(profile.UserId, profile.AvatarMediaId),
            coverUrl: UserProfileRoutes.CoverUrl(profile.UserId, profile.CoverMediaId),
            dateOfBirth: isOwner ? profile.DateOfBirth : null,
            birthday: canViewBirthday && profile.DateOfBirth is { } birthDate
                ? new BirthdayResponse(birthDate.Month, birthDate.Day)
                : null,
            birthdayVisibility: isOwner ? profile.BirthdayVisibility.ToApiName().ToLowerInvariant() : null);
    }

    private static partial UserProfileResponse MapProfileResponse(
        UserProfileRepository.UserProfileProjection profile,
        string username,
        string? avatarUrl,
        string? coverUrl,
        DateOnly? dateOfBirth,
        BirthdayResponse? birthday,
        string? birthdayVisibility);

    [MapProperty("DateOfBirth.Month", nameof(BirthdayFriendResponse.Month))]
    [MapProperty("DateOfBirth.Day", nameof(BirthdayFriendResponse.Day))]
    [MapperIgnoreTarget(nameof(BirthdayFriendResponse.FriendshipState))]
    internal static partial BirthdayFriendResponse ToBirthdayFriendResponse(
        UserProfileRepository.BirthdayCandidate candidate,
        string username,
        string? avatarUrl);

    internal static partial UserPrivacySettingsResponse ToPrivacySettingsResponse(UserPrivacySettings settings);
}
