using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Profile.Projections;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendshipService(
    FriendshipRepository friendshipRepository,
    UserBlockService userBlockService,
    UserProfileRepository userProfileRepository,
    UserProfileService userProfileService,
    UserPrivacySettingsService userPrivacySettingsService,
    UserFollowService userFollowService)
{
    public async Task UnfriendAsync(
        Guid actorUserId,
        Guid otherUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == otherUserId)
        {
            throw new BusinessException(ErrorCode.SELF_UNFRIEND_NOT_ALLOWED);
        }

        var pair = UserPair.Create(actorUserId, otherUserId);

        var friendship = await friendshipRepository.FindAsync(
            UserPair.MatchesFriendship(pair),
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.FRIENDSHIP_NOT_FOUND);

        if (!friendship.Contains(actorUserId))
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        await userFollowService.RemoveFollowsBetweenUsersAsync(
            actorUserId,
            otherUserId,
            cancellationToken);

        await friendshipRepository.DeleteAsync(
            friendship,
            autoSave: true,
            cancellationToken: cancellationToken);
    }

    public Task<PagedResponse<FriendResponse>> GetFriendsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null) =>
        LoadFriendsPageWithProfilesAsync(actorUserId, actorUserId, offset, limit, cancellationToken, search);

    public async Task<PagedResponse<FriendResponse>> GetVisibleFriendsAsync(
        Guid viewerUserId,
        Guid targetUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null)
    {
        await userProfileService.EnsureActiveProfileAsync(targetUserId, cancellationToken);
        await userPrivacySettingsService.EnsureCanViewRelationshipListAsync(
            viewerUserId, targetUserId, isFollowList: false, cancellationToken);

        return await LoadFriendsPageWithProfilesAsync(viewerUserId, targetUserId, offset, limit, cancellationToken, search);
    }

    private async Task<PagedResponse<FriendResponse>> LoadFriendsPageWithProfilesAsync(
        Guid viewerUserId,
        Guid ownerUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken,
        string? search)
    {
        var matchingUserIds = string.IsNullOrWhiteSpace(search)
            ? null
            : userProfileRepository.QueryVisibleUserIdsByDisplayName(viewerUserId, search);
        var page = await friendshipRepository.LoadFriendsPageAsync(
            ownerUserId,
            offset,
            limit,
            cancellationToken,
            matchingUserIds);

        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            page.Items.Select(friend => friend.UserId), cancellationToken, viewerUserId);

        var items = page.Items.Select(
            friend => friend with { Profile = profiles.GetValueOrDefault(friend.UserId) }).ToList();

        return page with { Items = items };
    }

    public async Task<MutualFriendsResponse> GetMutualFriendsAsync(
        Guid actorUserId,
        Guid otherUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null)
    {
        if (actorUserId == otherUserId)
        {
            throw new BusinessException(ErrorCode.SELF_MUTUAL_FRIENDS_NOT_ALLOWED);
        }

        await userProfileService.EnsureActiveProfileAsync(otherUserId, cancellationToken);
        await userBlockService.EnsureNotBlockedAsync(
            actorUserId,
            otherUserId,
            cancellationToken,
            errorCode: ErrorCode.USER_NOT_FOUND);

        var firstFriends = friendshipRepository.QueryFriendIds(actorUserId);

        var secondFriends = friendshipRepository.QueryFriendIds(otherUserId);

        var mutual = firstFriends.Intersect(secondFriends);

        if (!string.IsNullOrWhiteSpace(search))
        {
            mutual = mutual.Intersect(userProfileRepository.QueryVisibleUserIdsByDisplayName(actorUserId, search));
        }

        var total = await mutual.CountAsync(cancellationToken);

        var userIds = await mutual.OrderBy(id => id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            userIds, cancellationToken, viewerUserId: actorUserId);

        var visibleProfiles = userIds.Select(id => profiles.GetValueOrDefault(id))
            .OfType<AuthorDisplayIdentity>()
            .ToList();

        return new MutualFriendsResponse(total, userIds, offset, limit, visibleProfiles);
    }
}
