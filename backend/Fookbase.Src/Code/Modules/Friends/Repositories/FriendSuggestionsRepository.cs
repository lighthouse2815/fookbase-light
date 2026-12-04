using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Modules.Profile.Projections;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class FriendSuggestionsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, UserProfile>(dbContextProvider)
{
    private const int CandidateLimitPerSource = 250;
    private const int MutualFriendWeight = 3;
    private const int SharedGroupWeight = 2;
    private const int SharedPageWeight = 1;

    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    private IQueryable<Guid> QueryMutualFriendCandidates(IQueryable<Guid> viewerFriendIds) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => viewerFriendIds.Contains(friendship.User1Id))
            .Select(friendship => friendship.User2Id)
            .Concat(dbContext.Friendships.AsNoTracking()
                .Where(friendship => viewerFriendIds.Contains(friendship.User2Id))
                .Select(friendship => friendship.User1Id));

    private IQueryable<Guid> QuerySharedGroupCandidates(Guid viewerUserId) =>
        from viewerMembership in dbContext.GroupMembers.AsNoTracking()
        join candidateMembership in dbContext.GroupMembers.AsNoTracking()
            on viewerMembership.GroupId equals candidateMembership.GroupId
        join groupEntity in dbContext.Groups.AsNoTracking() on viewerMembership.GroupId equals groupEntity.Id
        where viewerMembership.UserId == viewerUserId &&
              candidateMembership.UserId != viewerUserId &&
              groupEntity.DeletedAtUtc == null
        select candidateMembership.UserId;

    private IQueryable<Guid> QuerySharedPageCandidates(Guid viewerUserId) =>
        from viewerFollower in dbContext.PageFollowers.AsNoTracking()
        join candidateFollower in dbContext.PageFollowers.AsNoTracking()
            on viewerFollower.PageId equals candidateFollower.PageId
        join page in dbContext.Pages.AsNoTracking() on viewerFollower.PageId equals page.Id
        where viewerFollower.UserId == viewerUserId &&
              candidateFollower.UserId != viewerUserId &&
              page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED
        select candidateFollower.UserId;

    private IQueryable<Guid> QueryFriendIds(Guid viewerUserId) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == viewerUserId || friendship.User2Id == viewerUserId)
            .Select(friendship => friendship.User1Id == viewerUserId
                ? friendship.User2Id
                : friendship.User1Id);

    internal async Task<PagedResponse<FriendSuggestionResponse>> GetSuggestionsAsync(
        Guid viewerUserId, int offset, int limit, CancellationToken cancellationToken)
    {
        var viewerFriendIds = QueryFriendIds(viewerUserId);
        var candidateIds = QueryCandidateIds(viewerUserId, viewerFriendIds, CandidateLimitPerSource);
        var profiles = dbContext.UserProfiles.AsNoTracking();
        var scored =
            from candidateUserId in candidateIds
            join profile in profiles on candidateUserId equals profile.UserId
            join user in dbContext.Users.AsNoTracking() on candidateUserId equals user.Id
            where candidateUserId != viewerUserId && user.IsActive &&
                  !dbContext.Friendships.AsNoTracking().Any(friendship =>
                      (friendship.User1Id == viewerUserId && friendship.User2Id == candidateUserId) ||
                      (friendship.User2Id == viewerUserId && friendship.User1Id == candidateUserId)) &&
                  !dbContext.FriendRequests.AsNoTracking().Any(request =>
                      request.Status == FriendRequestStatus.PENDING &&
                      ((request.SenderUserId == viewerUserId && request.ReceiverUserId == candidateUserId) ||
                       (request.SenderUserId == candidateUserId && request.ReceiverUserId == viewerUserId))) &&
                  !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                      (block.BlockerUserId == viewerUserId && block.BlockedUserId == candidateUserId) ||
                      (block.BlockerUserId == candidateUserId && block.BlockedUserId == viewerUserId))
            let mutualFriendCount = dbContext.Friendships.AsNoTracking().Count(candidateFriendship =>
                (candidateFriendship.User1Id == candidateUserId && viewerFriendIds.Contains(candidateFriendship.User2Id)) ||
                (candidateFriendship.User2Id == candidateUserId && viewerFriendIds.Contains(candidateFriendship.User1Id)))
            let sharedGroupCount = (
                from viewerMembership in dbContext.GroupMembers.AsNoTracking()
                join candidateMembership in dbContext.GroupMembers.AsNoTracking()
                    on viewerMembership.GroupId equals candidateMembership.GroupId
                join groupEntity in dbContext.Groups.AsNoTracking() on viewerMembership.GroupId equals groupEntity.Id
                where viewerMembership.UserId == viewerUserId &&
                      candidateMembership.UserId == candidateUserId &&
                      groupEntity.DeletedAtUtc == null
                select groupEntity.Id).Count()
            let sharedPageCount = (
                from viewerFollower in dbContext.PageFollowers.AsNoTracking()
                join candidateFollower in dbContext.PageFollowers.AsNoTracking()
                    on viewerFollower.PageId equals candidateFollower.PageId
                join page in dbContext.Pages.AsNoTracking() on viewerFollower.PageId equals page.Id
                where viewerFollower.UserId == viewerUserId &&
                      candidateFollower.UserId == candidateUserId &&
                      page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED
                select page.Id).Count()
            let score = mutualFriendCount * MutualFriendWeight +
                        sharedGroupCount * SharedGroupWeight +
                        sharedPageCount * SharedPageWeight
            select new
            {
                Profile = profile,
                MutualFriendCount = mutualFriendCount,
                Score = score,
                IsFollowing = dbContext.UserFollows.AsNoTracking().Any(follow =>
                    follow.FollowerUserId == viewerUserId && follow.FollowingUserId == candidateUserId)
            };

        var total = await scored.CountAsync(cancellationToken);
        var items = await scored
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Profile.UserId)
            .Skip(offset)
            .Take(limit)
            .Select(item => new FriendSuggestionResponse(
                new AuthorDisplayIdentity(
                    item.Profile.UserId,
                    item.Profile.DisplayName,
                    (item.Profile.AvatarMedia != null &&
                     item.Profile.AvatarMedia.MediaType == MediaType.IMAGE &&
                     item.Profile.AvatarMedia.DeletedAtUtc == null
                        ? item.Profile.AvatarMedia.Url
                        : null) ?? ProfileImageUrls.DefaultAvatar(item.Profile.Gender)),
                item.MutualFriendCount,
                item.IsFollowing))
            .ToListAsync(cancellationToken);

        return new PagedResponse<FriendSuggestionResponse>(items, offset, limit, total);
    }

    private IQueryable<Guid> QueryCandidateIds(Guid viewerUserId, IQueryable<Guid> viewerFriendIds, int limit) =>
        QueryMutualFriendCandidates(viewerFriendIds).Distinct().OrderBy(id => id).Take(limit)
            .Concat(QuerySharedGroupCandidates(viewerUserId).Distinct().OrderBy(id => id).Take(limit))
            .Concat(QuerySharedPageCandidates(viewerUserId).Distinct().OrderBy(id => id).Take(limit))
            .Distinct();
}
