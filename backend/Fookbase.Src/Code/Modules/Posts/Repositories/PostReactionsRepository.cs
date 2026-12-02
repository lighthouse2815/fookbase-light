using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Users.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostReactionsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PostReaction>(dbContextProvider)
{
    internal async Task<IQueryable<PostReaction>> QueryVisiblePostReactionsAsync(Guid postId, PostViewerContext viewer)
    {
        var dbContext = await GetDbContextAsync();
        return dbContext.PostReactions.AsNoTracking().Where(reaction => reaction.PostId == postId)
            .Where(reaction => !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                (block.BlockerUserId == viewer.UserId && block.BlockedAccountId == reaction.UserId) ||
                (block.BlockedAccountId == viewer.UserId && block.BlockerUserId == reaction.UserId)));
    }

    internal async Task<Dictionary<Guid, string>> LoadUsernamesAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id,
                user => user.UserName is { } userName ? PublicProfileHandle.From(userName) : user.Id.ToString(),
                cancellationToken);

    internal async Task<IQueryable<FriendRequest>> QueryPendingRequestRowsAsync(PostViewerContext viewer, Guid[] userIds) =>
        (await GetDbContextAsync()).FriendRequests.AsNoTracking()
            .Where(request => request.Status == FriendRequestStatus.PENDING &&
                ((request.SenderUserId == viewer.UserId && userIds.Contains(request.ReceiverUserId)) ||
                 (request.ReceiverUserId == viewer.UserId && userIds.Contains(request.SenderUserId))));

    internal Task<PostReaction?> FindPostReactionForUpdateAsync(
        Guid postId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        FindAsync(
            item => item.PostId == postId && item.UserId == actorUserId,
            includeDetails: false, cancellationToken: cancellationToken);
}
