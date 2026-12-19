using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Search.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Search.Repositories;

public sealed class SearchRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<PostMedia> QueryPostImages(IQueryable<Post> visiblePosts) =>
        dbContext.PostMedia.AsNoTracking()
            .Where(reference => reference.Media.DeletedAtUtc == null && reference.Media.MediaType == MediaType.IMAGE &&
                visiblePosts.Any(post => post.Id == reference.PostId));

    private IQueryable<UserProfile> QueryMatchingProfiles(IReadOnlySet<Guid> blockedUserIds, string contains) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => !blockedUserIds.Contains(profile.UserId))
            .Where(profile => EF.Functions.ILike(profile.DisplayName, contains));

    private IQueryable<ProfileRelationships> ProjectProfileRelationships(
        IQueryable<UserProfile> profiles, Guid viewerUserId)
    {
        var follows = dbContext.UserFollows.AsNoTracking();
        var friendships = dbContext.Friendships.AsNoTracking();
        var pendingFriendRequests = dbContext.FriendRequests.AsNoTracking()
            .Where(request => request.Status == FriendRequestStatus.PENDING);

        return profiles.Select(profile => new ProfileRelationships
        {
            Profile = profile,
            IsFollowing = follows.Any(follow =>
                follow.FollowerUserId == viewerUserId && follow.FollowingUserId == profile.UserId),
            FriendshipState = profile.UserId == viewerUserId ? "self" :
                friendships.Any(friendship =>
                    (friendship.User1Id == viewerUserId && friendship.User2Id == profile.UserId) ||
                    (friendship.User1Id == profile.UserId && friendship.User2Id == viewerUserId)) ? "friends" :
                pendingFriendRequests.Any(request =>
                    request.SenderUserId == viewerUserId && request.ReceiverUserId == profile.UserId) ? "request_sent" :
                pendingFriendRequests.Any(request =>
                    request.SenderUserId == profile.UserId && request.ReceiverUserId == viewerUserId) ? "request_received" : "none"
        });
    }

    private sealed class ProfileRelationships
    {
        public required UserProfile Profile { get; init; }
        public bool IsFollowing { get; init; }
        public required string FriendshipState { get; init; }
    }

    private IQueryable<Group> QueryMatchingGroups(Guid viewerUserId, string contains) =>
        dbContext.Groups.AsNoTracking()
            .Where(group => group.DeletedAtUtc == null &&
                            (group.Privacy == GroupPrivacy.PUBLIC ||
                             dbContext.GroupMembers.Any(member =>
                                 member.GroupId == group.Id && member.UserId == viewerUserId)))
            .Where(group => EF.Functions.ILike(group.Name, contains) ||
                            group.Description != null && EF.Functions.ILike(group.Description, contains));

    private IQueryable<Page> QueryMatchingPages(string contains) =>
        dbContext.Pages.AsNoTracking()
            .Where(page => page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED)
            .Where(page => EF.Functions.ILike(page.Name, contains) ||
                           EF.Functions.ILike(page.Username, contains) ||
                           EF.Functions.ILike(page.Category, contains) ||
                           page.Bio != null && EF.Functions.ILike(page.Bio, contains));

    private IQueryable<Event> QueryMatchingEvents(string contains) =>
        dbContext.Events.AsNoTracking()
            .Where(item => item.DeletedAtUtc == null && item.Status == EventStatus.PUBLISHED &&
                item.Privacy == EventPrivacy.PUBLIC && item.StartsAtUtc >= DateTimeOffset.UtcNow &&
                (EF.Functions.ILike(item.Name, contains) ||
                 item.Description != null && EF.Functions.ILike(item.Description, contains)));

    internal Task<Dictionary<Guid, string>> LoadHostNamesAsync(
        Guid[] groupIds,
        Guid[] pageIds,
        Guid[] userIds,
        CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().Where(x => groupIds.Contains(x.Id)).Select(x => new { x.Id, x.Name })
            .Concat(dbContext.Pages.AsNoTracking().Where(x => pageIds.Contains(x.Id)).Select(x => new { x.Id, x.Name }))
            .Concat(dbContext.UserProfiles.AsNoTracking().Where(x => userIds.Contains(x.UserId)).Select(x => new { Id = x.UserId, Name = x.DisplayName }))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

    internal Task<Dictionary<Guid, string>> LoadGroupNamesAsync(Guid[] groupIds, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking()
            .Where(group => groupIds.Contains(group.Id) && group.DeletedAtUtc == null)
            .ToDictionaryAsync(group => group.Id, group => group.Name, cancellationToken);

    internal IQueryable<Post> QueryProfilePosts(PostViewerContext viewer) =>
        PostVisibility.ApplyDirectAccess(dbContext.Posts.AsNoTracking(), viewer)
            .Where(post => post.PostType == PostType.STANDARD);

    internal IQueryable<Post> QueryGroupPosts(PostViewerContext viewer) =>
        from post in dbContext.Posts.AsNoTracking()
        join groupItem in dbContext.Groups.AsNoTracking() on post.ContainerId equals groupItem.Id
        where post.PostType == PostType.STANDARD && post.DeletedAtUtc == null &&
              post.ContainerType == PostContainerType.GROUP && groupItem.DeletedAtUtc == null &&
              (groupItem.Privacy == GroupPrivacy.PUBLIC ||
               dbContext.GroupMembers.Any(member => member.GroupId == groupItem.Id && member.UserId == viewer.UserId)) &&
              (post.AuthorUserId == viewer.UserId || !viewer.BlockedUserIds.Contains(post.AuthorUserId))
        select post;

    internal IQueryable<Post> QueryPagePosts() =>
        from post in dbContext.Posts.AsNoTracking()
        join page in dbContext.Pages.AsNoTracking() on post.ContainerId equals page.Id
        where post.PostType == PostType.STANDARD && post.DeletedAtUtc == null &&
              post.ContainerType == PostContainerType.PAGE && page.DeletedAtUtc == null &&
              page.Status == PageStatus.PUBLISHED
        select post;

    internal async Task<(IReadOnlyList<UserProfileSummaryResponse> Items, int Total)> SearchProfilesAsync(
        string? normalizedQuery,
        int offset,
        int limit,
        Guid viewerUserId,
        CancellationToken cancellationToken
    )
    {
        var blockedUsers = dbContext.BlockedUsers.AsNoTracking();
        var profiles = dbContext.UserProfiles.AsNoTracking()
            .Where(profile => !blockedUsers.Any(block =>
                (block.BlockerUserId == viewerUserId && block.BlockedUserId == profile.UserId) ||
                (block.BlockerUserId == profile.UserId && block.BlockedUserId == viewerUserId)));
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            profiles = profiles.Where(profile => profile.DisplayName.ToLower().Contains(normalizedQuery));
        }

        var total = await profiles.CountAsync(cancellationToken);
        var page = profiles
            .OrderBy(profile => profile.DisplayName)
            .ThenBy(profile => profile.UserId)
            .Skip(offset)
            .Take(limit);
        var items = await (
            from row in ProjectProfileRelationships(page, viewerUserId)
            let profile = row.Profile
            select new UserProfileSummaryResponse(
                profile.UserId,
                profile.DisplayName,
                (profile.AvatarMedia != null &&
                 profile.AvatarMedia.MediaType == MediaType.IMAGE && profile.AvatarMedia.DeletedAtUtc == null
                    ? profile.AvatarMedia.Url
                    : null) ?? ProfileImageUrls.DefaultAvatar(profile.Gender),
                row.IsFollowing,
                row.FriendshipState)).ToListAsync(cancellationToken);

        return (items, total);
    }

    internal Task<List<PersonRow>> SearchPeopleAsync(
        PostViewerContext viewer, string query, int? afterRank, string? afterName, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        var profiles = QueryMatchingProfiles(viewer.BlockedUserIds, contains);
        var ranked =
            from row in ProjectProfileRelationships(profiles, viewer.UserId)
            let profile = row.Profile
            select new
            {
                profile.UserId,
                profile.DisplayName,
                profile.Bio,
                FollowerCount = dbContext.UserFollows.AsNoTracking().Count(follow =>
                    follow.FollowingUserId == profile.UserId &&
                    dbContext.Users.Any(user => user.Id == follow.FollowerUserId && user.IsActive) &&
                    dbContext.UserProfiles.Any(other => other.UserId == follow.FollowerUserId) &&
                    !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                        (block.BlockerUserId == follow.FollowerUserId && block.BlockedUserId == profile.UserId) ||
                        (block.BlockerUserId == profile.UserId && block.BlockedUserId == follow.FollowerUserId)) &&
                    !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                        (block.BlockerUserId == viewer.UserId && block.BlockedUserId == follow.FollowerUserId) ||
                        (block.BlockerUserId == follow.FollowerUserId && block.BlockedUserId == viewer.UserId))),
                FollowingCount = dbContext.UserFollows.AsNoTracking().Count(follow =>
                    follow.FollowerUserId == profile.UserId &&
                    dbContext.Users.Any(user => user.Id == follow.FollowingUserId && user.IsActive) &&
                    dbContext.UserProfiles.Any(other => other.UserId == follow.FollowingUserId) &&
                    !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                        (block.BlockerUserId == profile.UserId && block.BlockedUserId == follow.FollowingUserId) ||
                        (block.BlockerUserId == follow.FollowingUserId && block.BlockedUserId == profile.UserId)) &&
                    !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                        (block.BlockerUserId == viewer.UserId && block.BlockedUserId == follow.FollowingUserId) ||
                        (block.BlockerUserId == follow.FollowingUserId && block.BlockedUserId == viewer.UserId))),
                row.IsFollowing,
                IsFollowedBy = dbContext.UserFollows.AsNoTracking().Any(follow =>
                    follow.FollowerUserId == profile.UserId && follow.FollowingUserId == viewer.UserId),
                row.FriendshipState,
                Rank = EF.Functions.ILike(profile.DisplayName, exact)
                    ? 0
                    : EF.Functions.ILike(profile.DisplayName, prefix)
                        ? 1
                        : 2
            };
        if (afterName is not null)
        {
            ranked = ranked.Where(item =>
                item.Rank > afterRank!.Value ||
                item.Rank == afterRank!.Value &&
                (string.Compare(item.DisplayName, afterName) > 0 ||
                 item.DisplayName == afterName && item.UserId.CompareTo(afterId!.Value) > 0));
        }

        return ranked
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.DisplayName)
            .ThenBy(item => item.UserId)
            .Take(limit + 1)
            .Select(item => new PersonRow(
                item.UserId,
                item.DisplayName,
                item.Bio,
                item.FollowerCount,
                item.FollowingCount,
                item.IsFollowing,
                item.IsFollowedBy,
                item.FriendshipState,
                item.Rank))
            .ToListAsync(cancellationToken);
    }

    internal sealed record PersonRow(
        Guid UserId,
        string DisplayName,
        string? Bio,
        int FollowerCount,
        int FollowingCount,
        bool IsFollowing,
        bool IsFollowedBy,
        string FriendshipState,
        int Rank);

    internal Task<List<GroupRow>> SearchGroupsAsync(
        Guid viewerUserId, string query, int? afterRank, int? afterCount, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        var ranked = QueryMatchingGroups(viewerUserId, contains)
            .Select(group => new
            {
                GroupId = group.Id,
                group.Name,
                group.Description,
                group.Privacy,
                group.CoverMediaId,
                group.MemberCount,
                IsMember = dbContext.GroupMembers.Any(member => member.GroupId == group.Id && member.UserId == viewerUserId),
                HasPendingRequest = dbContext.GroupJoinRequests.Any(request =>
                    request.GroupId == group.Id && request.RequesterUserId == viewerUserId &&
                    request.Status == GroupJoinRequestStatus.PENDING),
                Rank = EF.Functions.ILike(group.Name, exact) ? 0 :
                    EF.Functions.ILike(group.Name, prefix) ? 1 : 2
            });
        if (afterCount is not null)
        {
            ranked = ranked.Where(item =>
                item.Rank > afterRank!.Value ||
                item.Rank == afterRank!.Value &&
                (item.MemberCount < afterCount ||
                 item.MemberCount == afterCount && item.GroupId.CompareTo(afterId!.Value) > 0));
        }

        return ranked
            .OrderBy(item => item.Rank)
            .ThenByDescending(item => item.MemberCount)
            .ThenBy(item => item.GroupId)
            .Take(limit + 1)
            .Select(item => new GroupRow(
                item.GroupId,
                item.Name,
                item.Description,
                item.Privacy,
                item.CoverMediaId,
                item.MemberCount,
                item.IsMember,
                item.HasPendingRequest,
                item.Rank))
            .ToListAsync(cancellationToken);
    }

    internal sealed record GroupRow(
        Guid GroupId,
        string Name,
        string? Description,
        GroupPrivacy Privacy,
        Guid? CoverMediaId,
        int MemberCount,
        bool IsMember,
        bool HasPendingRequest,
        int Rank);

    internal Task<List<PageRow>> SearchPagesAsync(
        Guid viewerUserId, string query, int? afterRank, int? afterCount, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        var ranked = QueryMatchingPages(contains)
            .Select(page => new
            {
                PageId = page.Id,
                page.Name,
                page.Username,
                page.Category,
                page.Bio,
                page.AvatarMediaId,
                page.FollowerCount,
                ViewerIsFollowing = dbContext.PageFollowers.Any(follower => follower.PageId == page.Id && follower.UserId == viewerUserId),
                Rank = EF.Functions.ILike(page.Username, exact) ? 0 :
                    EF.Functions.ILike(page.Name, exact) ? 1 :
                    EF.Functions.ILike(page.Username, prefix) ? 2 :
                    EF.Functions.ILike(page.Name, prefix) ? 3 : 4
            });
        if (afterCount is not null)
        {
            ranked = ranked.Where(item =>
                item.Rank > afterRank!.Value ||
                item.Rank == afterRank!.Value &&
                (item.FollowerCount < afterCount ||
                 item.FollowerCount == afterCount && item.PageId.CompareTo(afterId!.Value) > 0));
        }

        return ranked
            .OrderBy(item => item.Rank)
            .ThenByDescending(item => item.FollowerCount)
            .ThenBy(item => item.PageId)
            .Take(limit + 1)
            .Select(item => new PageRow(
                item.PageId,
                item.Name,
                item.Username,
                item.Category,
                item.Bio,
                item.AvatarMediaId,
                item.FollowerCount,
                item.ViewerIsFollowing,
                item.Rank))
            .ToListAsync(cancellationToken);
    }

    internal sealed record PageRow(
        Guid PageId,
        string Name,
        string Username,
        string Category,
        string? Bio,
        Guid? AvatarMediaId,
        int FollowerCount,
        bool ViewerIsFollowing,
        int Rank);

    internal Task<List<EventRow>> SearchEventsAsync(
        string query, long? afterTicks, Guid? afterId, int limit, CancellationToken cancellationToken)
    {
        var contains = "%" + query + "%";
        var events = QueryMatchingEvents(contains);
        if (afterTicks is not null)
        {
            var cursorTime = new DateTimeOffset(afterTicks.Value, TimeSpan.Zero);
            events = events.Where(item => item.StartsAtUtc > cursorTime ||
                item.StartsAtUtc == cursorTime && item.Id.CompareTo(afterId!.Value) > 0);
        }
        return events
            .OrderBy(item => item.StartsAtUtc).ThenBy(item => item.Id).Take(limit + 1)
            .Select(item => new EventRow(
                item.Id, item.Name, item.HostType, item.HostId, item.StartsAtUtc, item.LocationType,
                item.LocationName, item.CoverMediaId,
                dbContext.EventParticipants.Count(p => p.EventId == item.Id && p.Status == EventParticipantStatus.GOING),
                dbContext.EventParticipants.Count(p => p.EventId == item.Id && p.Status == EventParticipantStatus.INTERESTED)))
            .ToListAsync(cancellationToken);
    }

    internal sealed record EventRow(
        Guid Id, string Name, EventHostType HostType, Guid HostId, DateTimeOffset StartsAtUtc,
        EventLocationType LocationType, string? LocationName, Guid? CoverMediaId, int Going, int Interested);

    internal IQueryable<Post> QueryVisibleReels(PostViewerContext viewer) =>
        PostVisibility.ApplyDirectAccess(dbContext.Posts.AsNoTracking(), viewer)
            .Where(post => post.PostType == PostType.REEL &&
                           dbContext.PostMedia.Any(postMedia =>
                               postMedia.PostId == post.Id &&
                               dbContext.MediaAssets.Any(asset =>
                                   asset.Id == postMedia.MediaId &&
                                   asset.MediaType == MediaType.VIDEO &&
                                   asset.DeletedAtUtc == null &&
                                   asset.PosterUrl != null &&
                                   asset.DurationMs != null &&
                                   asset.Width != null &&
                                   asset.Height != null)));

    internal Task<Dictionary<Guid, ReelMediaRow>> LoadReelMediaAsync(
        Guid[] reelIds, CancellationToken cancellationToken) =>
        (
            from postMedia in dbContext.PostMedia.AsNoTracking()
            join asset in dbContext.MediaAssets.AsNoTracking() on postMedia.MediaId equals asset.Id
            where reelIds.Contains(postMedia.PostId) && asset.MediaType == MediaType.VIDEO &&
                  asset.DeletedAtUtc == null &&
                  asset.PosterUrl != null &&
                  asset.DurationMs != null && asset.Width != null && asset.Height != null
            select new ReelMediaRow(postMedia.PostId, postMedia.MediaId, asset.DurationMs ?? 0,
                asset.Width ?? 0, asset.Height ?? 0))
            .ToDictionaryAsync(row => row.ReelId, cancellationToken);

    internal sealed record ReelMediaRow(Guid ReelId, Guid MediaId, long DurationMs, int Width, int Height);
}
