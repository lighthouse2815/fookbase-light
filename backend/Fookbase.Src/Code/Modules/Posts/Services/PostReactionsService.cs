using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostReactionsService(
    PostReactionsRepository repository,
    IRepository<CommentReaction> commentReactionRepository,
    PostsRepository postsRepository,
    PostCommentsRepository commentsRepository,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    PostCommentsService commentsService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<PostResponse>> SetReactionAsync(
        PostViewerContext actor,
        Guid postId,
        string reactionType,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ReactionType>(reactionType, true, out var parsedReaction) ||
            !Enum.IsDefined(parsedReaction))
        {
            return ApplicationResult<PostResponse>.Failure(new ApplicationError(
                "invalid_reaction_type",
                "Reaction type must be one of: like, love, haha, wow, sad, angry.",
                ApplicationErrorType.VALIDATION));
        }

        return (await ChangeReactionAsync(
            actor.UserId,
            postId,
            parsedReaction,
            actor,
            cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult<PostResponse>> RemoveReactionAsync(
        PostViewerContext actor,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        (await ChangeReactionAsync(actor.UserId, postId, null, actor, cancellationToken)).ToApplicationResult();

    public async Task<ApplicationResult<PagedResponse<PostReactionResponse>>> GetReactionsAsync(
        PostViewerContext viewer,
        Guid postId,
        string? reactionType,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var paginationError = PostsService.ValidatePagination(offset, limit);
        if (paginationError is not null)
        {
            return ApplicationResult<PagedResponse<PostReactionResponse>>.Failure(paginationError);
        }

        ReactionType? parsedReaction = null;
        if (!string.IsNullOrWhiteSpace(reactionType) &&
            (!Enum.TryParse<ReactionType>(reactionType, true, out var parsed) || !Enum.IsDefined(parsed)))
        {
            return ApplicationResult<PagedResponse<PostReactionResponse>>.Failure(new ApplicationError(
                "invalid_reaction_type",
                "Reaction type must be one of: like, love, haha, wow, sad, angry.",
                ApplicationErrorType.VALIDATION));
        }
        else if (!string.IsNullOrWhiteSpace(reactionType))
        {
            parsedReaction = Enum.Parse<ReactionType>(reactionType, true);
        }

        return (await GetReactionsCoreAsync(
            viewer, postId, parsedReaction, offset, limit, cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult<CommentResponse>> SetCommentReactionAsync(
        PostViewerContext actor,
        Guid commentId,
        string reactionType,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ReactionType>(reactionType, true, out var parsedReaction) ||
            !Enum.IsDefined(parsedReaction))
        {
            return ApplicationResult<CommentResponse>.Failure(new ApplicationError(
                "invalid_reaction_type",
                "Reaction type must be one of: like, love, haha, wow, sad, angry.",
                ApplicationErrorType.VALIDATION));
        }

        var error = await ChangeCommentReactionAsync(
            actor.UserId,
            commentId,
            parsedReaction,
            actor,
            cancellationToken);
        if (error != PostsServiceError.NONE)
        {
            return ApplicationResult<CommentResponse>.Failure(error.ToApplicationError());
        }

        return ApplicationResult<CommentResponse>.Success(
            (await commentsService.GetCommentResponseAsync(commentId, actor.UserId, cancellationToken))!);
    }

    public async Task<ApplicationResult<CommentResponse>> RemoveCommentReactionAsync(
        PostViewerContext actor,
        Guid commentId,
        CancellationToken cancellationToken = default)
    {
        var error = await ChangeCommentReactionAsync(
            actor.UserId,
            commentId,
            null,
            actor,
            cancellationToken);
        if (error != PostsServiceError.NONE)
        {
            return ApplicationResult<CommentResponse>.Failure(error.ToApplicationError());
        }

        return ApplicationResult<CommentResponse>.Success(
            (await commentsService.GetCommentResponseAsync(commentId, actor.UserId, cancellationToken))!);
    }

    private async Task<PostsServiceResult<PagedResponse<PostReactionResponse>>> GetReactionsCoreAsync(
        PostViewerContext viewer,
        Guid postId,
        ReactionType? reactionType,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            return PostsServiceResult<PagedResponse<PostReactionResponse>>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        var query = await repository.QueryVisiblePostReactionsAsync(postId, viewer);
        if (reactionType is not null)
        {
            query = query.Where(reaction => reaction.Type == reactionType.Value);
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
        var profiles = userIds.Length == 0
            ? new Dictionary<Guid, UserReactionProfile>()
            : await (await postsRepository.QueryAuthorProfilesAsync(userIds))
                .Select(profile => new UserReactionProfile(
                    profile.UserId,
                    profile.DisplayName,
                    UserProfileRoutes.AvatarUrl(profile.UserId, profile.AvatarMediaId)))
                .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        var usernames = userIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await repository.LoadUsernamesAsync(userIds, cancellationToken);
        var pendingRequestRows = await (await repository.QueryPendingRequestRowsAsync(viewer, userIds))
            .Select(request => new { request.Id, request.SenderUserId, request.ReceiverUserId })
            .ToListAsync(cancellationToken);
        var pendingRequests = pendingRequestRows.ToDictionary(
            request => request.SenderUserId == viewer.UserId ? request.ReceiverUserId : request.SenderUserId,
            request => (Status: request.SenderUserId == viewer.UserId ? "request_sent" : "request_received", RequestId: request.Id));
        var items = reactions.Select(reaction =>
        {
            var profile = profiles.GetValueOrDefault(reaction.UserId);
            var username = usernames.GetValueOrDefault(reaction.UserId, reaction.UserId.ToString());
            var relationship = reaction.UserId == viewer.UserId
                ? ("self", (Guid?)null)
                : viewer.FriendUserIds.Contains(reaction.UserId)
                    ? ("friends", (Guid?)null)
                    : pendingRequests.TryGetValue(reaction.UserId, out var pending)
                        ? (pending.Status, (Guid?)pending.RequestId)
                        : ("none", (Guid?)null);
            return PostsMapper.ToReactionResponse(
                reaction,
                username,
                profile?.DisplayName ?? (username.Length == 0 ? "Người dùng" : username),
                profile?.AvatarUrl,
                relationship.Item1,
                relationship.Item2);
        }).ToList();

        return PostsServiceResult<PagedResponse<PostReactionResponse>>.Success(
            new PagedResponse<PostReactionResponse>(items, offset, limit, total));
    }

    private async Task<PostsServiceResult<PostResponse>> ChangeReactionAsync(
        Guid actorUserId,
        Guid postId,
        ReactionType? reactionType,
        PostViewerContext actor,
        CancellationToken cancellationToken)
    {
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null)
        {
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        var accessError = await postAccess.GetInteractionAccessErrorAsync(actor, post, cancellationToken);
        if (accessError != PostsServiceError.NONE)
        {
            return PostsServiceResult<PostResponse>.Failure(accessError);
        }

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
        return PostsServiceResult<PostResponse>.Success(
            (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0]);
    }

    private async Task<PostsServiceError> ChangeCommentReactionAsync(
        Guid actorUserId,
        Guid commentId,
        ReactionType? reactionType,
        PostViewerContext actor,
        CancellationToken cancellationToken)
    {
        var comment = await commentsRepository.FindActiveCommentAsync(commentId, cancellationToken);
        if (comment is null)
        {
            return PostsServiceError.COMMENT_NOT_FOUND;
        }

        var post = await postsRepository.FindActivePostAsync(comment.PostId, cancellationToken);
        if (post is null)
        {
            return PostsServiceError.POST_NOT_FOUND;
        }

        var accessError = await postAccess.GetInteractionAccessErrorAsync(actor, post, cancellationToken);
        if (accessError != PostsServiceError.NONE)
        {
            return accessError;
        }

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

        return PostsServiceError.NONE;
    }

    internal sealed record ReactionListRow(Guid UserId, ReactionType Type);

    private sealed record UserReactionProfile(Guid UserId, string DisplayName, string? AvatarUrl);
}
