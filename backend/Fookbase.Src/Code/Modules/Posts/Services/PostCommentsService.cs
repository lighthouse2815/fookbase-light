using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Profile.Projections;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostCommentsService(
    PostCommentsRepository repository,
    PostsRepository postsRepository,
    UserProfileRepository userProfiles,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    PagePostAccessService pagePostAccessService,
    PostAccessService postAccess,
    TimeProvider timeProvider)
{
    internal async Task<CommentResponse?> GetCommentResponseAsync(
        Guid commentId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var comment = await repository.FindActiveCommentAsync(commentId, cancellationToken);
        return comment is null
            ? null
            : (await LoadCommentResponsesAsync([comment], viewerUserId, cancellationToken))[0];
    }

    private static void ValidateContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > 5_000)
        {
            throw new BusinessException(ErrorCode.INVALID_COMMENT_CONTENT);
        }
    }

    public async Task<CommentResponse> CreateCommentAsync(
        PostViewerContext actor,
        Guid postId,
        Guid? parentCommentId,
        string content,
        CancellationToken cancellationToken = default)
    {
        ValidateContent(content);
        var authorUserId = actor.UserId;
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        await postAccess.EnsureInteractionAccessAsync(actor, post, cancellationToken);

        if (parentCommentId is not null)
        {
            var parent = await repository.FindActiveCommentAsync(parentCommentId.Value, cancellationToken);
            if (parent is null)
            {
                throw new BusinessException(ErrorCode.PARENT_COMMENT_NOT_FOUND);
            }

            if (parent.PostId != postId || parent.ParentCommentId is not null)
            {
                throw new BusinessException(ErrorCode.INVALID_PARENT_COMMENT);
            }
        }

        var now = timeProvider.GetUtcNow();
        var comment = new Comment(Guid.NewGuid(), postId, authorUserId, parentCommentId, content, now);

        await repository.InsertAsync(comment, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(
            post.AuthorUserId,
            authorUserId,
            NotificationType.POST_COMMENT,
            NotificationEntityType.POST,
            post.Id,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }
        return (await LoadCommentResponsesAsync([comment], actor.UserId, cancellationToken))[0];
    }

    public async Task<CommentResponse> UpdateCommentAsync(
        Guid actorUserId,
        Guid commentId,
        string content,
        CancellationToken cancellationToken = default)
    {
        ValidateContent(content);
        var comment = await repository.FindActiveCommentForUpdateAsync(commentId, cancellationToken);
        if (comment is null)
        {
            throw new BusinessException(ErrorCode.COMMENT_NOT_FOUND);
        }

        if (comment.AuthorUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (!await postsRepository.ActivePostExistsAsync(comment.PostId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        comment.Update(content, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await LoadCommentResponsesAsync([comment], actorUserId, cancellationToken))[0];
    }

    public async Task DeleteCommentAsync(
        Guid actorUserId,
        Guid commentId,
        CancellationToken cancellationToken = default)
    {
        var comment = await repository.FindActiveCommentForUpdateAsync(commentId, cancellationToken);
        if (comment is null)
        {
            throw new BusinessException(ErrorCode.COMMENT_NOT_FOUND);
        }

        if (comment.AuthorUserId != actorUserId &&
            !await pagePostAccessService.CanModerateCommentAsync(comment.PostId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        comment.Delete(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResponse<CommentResponse>> GetCommentsAsync(
        PostViewerContext? viewer,
        Guid postId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        PostsService.ValidatePagination(offset, limit);
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        var query = repository.QueryActivePostComments(postId);
        var total = await query.CountAsync(cancellationToken);
        var comments = await query
            .OrderBy(comment => comment.CreatedAtUtc)
            .ThenBy(comment => comment.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return new PagedResponse<CommentResponse>(
            await LoadCommentResponsesAsync(comments, viewer?.UserId, cancellationToken), offset, limit, total);
    }

    private async Task<IReadOnlyList<CommentResponse>> LoadCommentResponsesAsync(
        IReadOnlyList<Comment> comments,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (comments.Count == 0)
        {
            return [];
        }

        var commentIds = comments.Select(comment => comment.Id).ToArray();
        var authorIds = comments.Select(comment => comment.AuthorUserId).Distinct().ToArray();
        var authors = await userProfiles.LoadAuthorIdentitiesAsync(authorIds, cancellationToken);
        var mentionRows = await repository.QueryCommentMentions(commentIds)
            .Select(mention => new ContentMentionRow(mention.CommentId, mention.MentionedUserId, mention.StartIndex, mention.Length))
            .ToListAsync(cancellationToken);
        var mentionedUserIds = mentionRows.Select(mention => mention.UserId).Distinct().ToArray();
        var profiles = mentionedUserIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await postsRepository.LoadMentionedProfilesAsync(mentionedUserIds, cancellationToken);
        var reactionRows = await repository.QueryReactionRows(commentIds)
            .Select(reaction => new { reaction.CommentId, reaction.UserId, reaction.Type })
            .ToListAsync(cancellationToken);
        var reactionCounts = reactionRows
            .GroupBy(reaction => reaction.CommentId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyDictionary<string, int>)group
                    .GroupBy(reaction => reaction.Type.ToString().ToLowerInvariant())
                    .ToDictionary(reaction => reaction.Key, reaction => reaction.Count()));
        var viewerReactions = viewerUserId is null
            ? new Dictionary<Guid, string>()
            : reactionRows
                .Where(reaction => reaction.UserId == viewerUserId)
                .ToDictionary(reaction => reaction.CommentId, reaction => reaction.Type.ToString().ToLowerInvariant());

        return comments.Select(comment => PostsMapper.ToCommentResponse(
            comment,
            reactionCounts.GetValueOrDefault(comment.Id, new Dictionary<string, int>()),
            viewerReactions.GetValueOrDefault(comment.Id),
            mentionRows
                .Where(mention => mention.SourceId == comment.Id && profiles.ContainsKey(mention.UserId))
                .OrderBy(mention => mention.StartIndex)
                .Select(mention => PostsMapper.ToMentionResponse(mention, profiles[mention.UserId]))
                .ToList(),
            authors.TryGetValue(comment.AuthorUserId, out var author) ? ToAuthorResponse(author) : null)).ToList();
    }

    private static CommentAuthorResponse ToAuthorResponse(AuthorDisplayIdentity author) =>
        new(author.UserId, string.Empty, author.DisplayName, author.AvatarUrl);
}
