using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Profile.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostReactionsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PostReaction>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<PostReaction> QueryVisiblePostReactions(Guid postId, PostViewerContext viewer)
    {
        return dbContext.PostReactions.AsNoTracking().Where(reaction => reaction.PostId == postId)
            .Where(reaction => !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                (block.BlockerUserId == viewer.UserId && block.BlockedAccountId == reaction.UserId) ||
                (block.BlockedAccountId == viewer.UserId && block.BlockerUserId == reaction.UserId)));
    }

    internal async Task<Dictionary<Guid, string>> LoadUsernamesAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        await dbContext.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id,
                user => user.UserName is { } userName ? PublicProfileHandle.From(userName) : user.Id.ToString(),
                cancellationToken);

    internal IQueryable<FriendRequest> QueryPendingRequestRows(PostViewerContext viewer, Guid[] userIds) =>
        dbContext.FriendRequests.AsNoTracking()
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
