using Fookbase.Api.Modules.Users.Entities;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Config;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class FriendSuggestionsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, UserProfile>(dbContextProvider)
{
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

    internal async Task<(List<SuggestionRow> Rows, int Total)> GetSuggestionsAsync(
        Guid viewerUserId, FriendSuggestionCursor? cursor, int limit,
        FriendSuggestionOptions options, CancellationToken cancellationToken)
    {
        var viewerFriendIds = QueryFriendIds(viewerUserId);
        var candidateIds = QueryCandidateIds(viewerUserId, viewerFriendIds, options.CandidateLimitPerSource);
        var profiles = (await GetDbSetAsync()).AsNoTracking();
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
                      (block.BlockerUserId == viewerUserId && block.BlockedAccountId == candidateUserId) ||
                      (block.BlockerUserId == candidateUserId && block.BlockedAccountId == viewerUserId))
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
            let score = mutualFriendCount * options.MutualFriendWeight +
                        sharedGroupCount * options.SharedGroupWeight +
                        sharedPageCount * options.SharedPageWeight
            select new
            {
                UserId = candidateUserId,
                Username = user.UserName,
                profile.DisplayName,
                profile.AvatarMediaId,
                MutualFriendCount = mutualFriendCount,
                SharedGroupCount = sharedGroupCount,
                SharedPageCount = sharedPageCount,
                Score = score,
                IsFollowing = dbContext.UserFollows.AsNoTracking().Any(follow =>
                    follow.FollowerUserId == viewerUserId && follow.FollowingUserId == candidateUserId)
            };

        var total = await scored.CountAsync(cancellationToken);
        if (cursor is not null)
        {
            scored = scored.Where(item =>
                item.Score < cursor.Score ||
                (item.Score == cursor.Score && item.UserId.CompareTo(cursor.UserId) > 0));
        }

        var rows = await scored
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.UserId)
            .Take(limit + 1)
            .Select(item => new SuggestionRow(
                item.UserId, item.Username, item.DisplayName, item.AvatarMediaId,
                item.MutualFriendCount, item.SharedGroupCount, item.SharedPageCount, item.Score, item.IsFollowing))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }

    private IQueryable<Guid> QueryCandidateIds(Guid viewerUserId, IQueryable<Guid> viewerFriendIds, int limit) =>
        QueryMutualFriendCandidates(viewerFriendIds).Distinct().OrderBy(id => id).Take(limit)
            .Concat(QuerySharedGroupCandidates(viewerUserId).Distinct().OrderBy(id => id).Take(limit))
            .Concat(QuerySharedPageCandidates(viewerUserId).Distinct().OrderBy(id => id).Take(limit))
            .Distinct();

    internal sealed record SuggestionRow(
        Guid UserId, string? Username, string DisplayName, Guid? AvatarMediaId,
        int MutualFriendCount, int SharedGroupCount, int SharedPageCount, int Score, bool IsFollowing);
}
