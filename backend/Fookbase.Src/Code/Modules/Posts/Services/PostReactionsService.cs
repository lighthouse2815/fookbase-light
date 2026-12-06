using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostReactionsService(
    PostReactionsRepository repository,
    IRepository<CommentReaction> commentReactionRepository,
    PostsRepository postsRepository,
    UserProfileRepository userProfiles,
    PostCommentsRepository commentsRepository,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    PostCommentsService commentsService,
    TimeProvider timeProvider)
{
    public Task<PostResponse> SetReactionAsync(
        PostViewerContext actor,
        Guid postId,
        string reactionType,
        CancellationToken cancellationToken = default) =>
        ChangeReactionAsync(actor.UserId, postId, ParseReactionType(reactionType), actor, cancellationToken);

    public Task<PostResponse> RemoveReactionAsync(
        PostViewerContext actor,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        ChangeReactionAsync(actor.UserId, postId, null, actor, cancellationToken);

    public Task<CommentResponse> SetCommentReactionAsync(
        PostViewerContext actor,
        Guid commentId,
        string reactionType,
        CancellationToken cancellationToken = default) =>
        ChangeCommentReactionAsync(actor.UserId, commentId, ParseReactionType(reactionType), actor, cancellationToken);

    public Task<CommentResponse> RemoveCommentReactionAsync(
        PostViewerContext actor,
        Guid commentId,
        CancellationToken cancellationToken = default) =>
        ChangeCommentReactionAsync(actor.UserId, commentId, null, actor, cancellationToken);

    public async Task<PagedResponse<PostReactionResponse>> GetReactionsAsync(
        PostViewerContext viewer,
        Guid postId,
        string? reactionType,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        PostsService.ValidatePagination(offset, limit);
        ReactionType? parsedReaction = string.IsNullOrWhiteSpace(reactionType) ? null : ParseReactionType(reactionType);
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        var query = repository.QueryVisiblePostReactions(postId, viewer);
        if (parsedReaction is not null)
        {
            query = query.Where(reaction => reaction.Type == parsedReaction.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var reactions = await query
            .OrderByDescending(reaction => reaction.UpdatedAtUtc ?? reaction.CreatedAtUtc)
            .ThenByDescending(reaction => reaction.UserId)
            .Skip(offset)
            .Take(limit)
            .Select(reaction => new ReactionListRow(reaction.UserId, reaction.Type))
            .ToListAsync(cancellationToken);
        var userIds = reactions.Select(reaction => reaction.UserId).ToArray();
        var profiles = await userProfiles.LoadAuthorIdentitiesAsync(userIds, cancellationToken);
        var pendingRequestRows = await repository.QueryPendingRequestRows(viewer, userIds)
            .Select(request => new { request.Id, request.SenderUserId, request.ReceiverUserId })
            .ToListAsync(cancellationToken);
        var pendingRequests = pendingRequestRows.ToDictionary(
            request => request.SenderUserId == viewer.UserId ? request.ReceiverUserId : request.SenderUserId,
            request => (Status: request.SenderUserId == viewer.UserId ? "request_sent" : "request_received", RequestId: request.Id));
        var items = reactions.Select(reaction =>
        {
            var profile = profiles.GetValueOrDefault(reaction.UserId);
            var relationship = reaction.UserId == viewer.UserId
                ? ("self", (Guid?)null)
                : viewer.FriendUserIds.Contains(reaction.UserId)
                    ? ("friends", (Guid?)null)
                    : pendingRequests.TryGetValue(reaction.UserId, out var pending)
                        ? (pending.Status, (Guid?)pending.RequestId)
                        : ("none", (Guid?)null);
            return PostsMapper.ToReactionResponse(
                reaction,
                string.Empty,
                profile?.DisplayName ?? "Người dùng",
                profile?.AvatarUrl,
                relationship.Item1,
                relationship.Item2);
        }).ToList();

        return new PagedResponse<PostReactionResponse>(items, offset, limit, total);
    }

    private async Task<PostResponse> ChangeReactionAsync(
        Guid actorUserId,
        Guid postId,
        ReactionType? reactionType,
        PostViewerContext actor,
        CancellationToken cancellationToken)
    {
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        await postAccess.EnsureInteractionAccessAsync(actor, post, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var reaction = await repository.FindPostReactionForUpdateAsync(postId, actorUserId, cancellationToken);
        if (reactionType is null)
        {
            if (reaction is not null)
            {
                await repository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            }
        }
        else if (reaction is null)
        {
            await repository.InsertAsync(
                new PostReaction(postId, actorUserId, reactionType.Value, now), cancellationToken: cancellationToken);
        }
        else
        {
            reaction.ChangeTo(reactionType.Value, now);
        }

        var notification = reactionType is null
            ? null
            : await notificationService.QueueAsync(
                post.AuthorUserId,
                actorUserId,
                NotificationType.POST_REACTION,
                NotificationEntityType.POST,
                post.Id,
                cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }
        return (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0];
    }

    private async Task<CommentResponse> ChangeCommentReactionAsync(
        Guid actorUserId,
        Guid commentId,
        ReactionType? reactionType,
        PostViewerContext actor,
        CancellationToken cancellationToken)
    {
        var comment = await commentsRepository.FindActiveCommentAsync(commentId, cancellationToken);
        if (comment is null)
        {
            throw new BusinessException(ErrorCode.COMMENT_NOT_FOUND);
        }

        var post = await postsRepository.FindActivePostAsync(comment.PostId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        await postAccess.EnsureInteractionAccessAsync(actor, post, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var reaction = await commentReactionRepository.FindAsync(
            item => item.CommentId == commentId && item.UserId == actorUserId,
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (reactionType is null)
        {
            if (reaction is not null)
            {
                await commentReactionRepository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            }
        }
        else if (reaction is null)
        {
            await commentReactionRepository.InsertAsync(
                new CommentReaction(commentId, actorUserId, reactionType.Value, now), cancellationToken: cancellationToken);
        }
        else
        {
            reaction.ChangeTo(reactionType.Value, now);
        }

        var notification = reactionType is null
            ? null
            : await notificationService.QueueAsync(
                comment.AuthorUserId,
                actorUserId,
                NotificationType.COMMENT_REACTION,
                NotificationEntityType.COMMENT,
                comment.Id,
                cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return (await commentsService.GetCommentResponseAsync(commentId, actorUserId, cancellationToken))!;
    }

    private static ReactionType ParseReactionType(string reactionType)
    {
        if (!Enum.TryParse<ReactionType>(reactionType, true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new BusinessException(ErrorCode.INVALID_REACTION_TYPE);
        }

        return parsed;
    }

    internal sealed record ReactionListRow(Guid UserId, ReactionType Type);
}
