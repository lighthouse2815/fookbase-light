using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostCommentsService(
    PostCommentsRepository repository,
    PostsRepository postsRepository,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    PagePostAccessService pagePostAccessService,
    PostAccessService postAccess,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<CommentResponse>> CreateCommentAsync(
        PostViewerContext actor,
        Guid postId,
        Guid? parentCommentId,
        string content,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateContent(content, 5_000, "comment");
        if (error is not null)
        {
            return ApplicationResult<CommentResponse>.Failure(error);
        }

        return (await CreateCommentCoreAsync(
            actor.UserId,
            postId,
            parentCommentId,
            content,
            actor,
            cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult<CommentResponse>> UpdateCommentAsync(
        Guid actorUserId,
        Guid commentId,
        string content,
        CancellationToken cancellationToken = default)
    {
        var error = ValidateContent(content, 5_000, "comment");
        if (error is not null)
        {
            return ApplicationResult<CommentResponse>.Failure(error);
        }

        return (await UpdateCommentCoreAsync(actorUserId, commentId, content, cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult> DeleteCommentAsync(
        Guid actorUserId,
        Guid commentId,
        CancellationToken cancellationToken = default) =>
        (await DeleteCommentCoreAsync(actorUserId, commentId, cancellationToken)).ToApplicationResult();

    public async Task<ApplicationResult<PagedResponse<CommentResponse>>> GetCommentsAsync(
        PostViewerContext? viewer,
        Guid postId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var error = PostsService.ValidatePagination(offset, limit);
        if (error is not null)
        {
            return ApplicationResult<PagedResponse<CommentResponse>>.Failure(error);
        }

        return (await GetCommentsCoreAsync(
            viewer,
            postId,
            offset,
            limit,
            cancellationToken)).ToApplicationResult();
    }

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

    private static ApplicationError? ValidateContent(string? content, int maximumLength, string resource)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > maximumLength)
        {
            return new ApplicationError(
                $"invalid_{resource}_content",
                $"The {resource} content must contain between 1 and {maximumLength} characters.",
                ApplicationErrorType.VALIDATION);
        }

        return null;
    }

    private async Task<PostsServiceResult<CommentResponse>> CreateCommentCoreAsync(
        Guid authorUserId,
        Guid postId,
        Guid? parentCommentId,
        string content,
        PostViewerContext actor,
        CancellationToken cancellationToken = default)
    {
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null)
        {
            return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        var accessError = await postAccess.GetInteractionAccessErrorAsync(actor, post, cancellationToken);
        if (accessError != PostsServiceError.NONE)
        {
            return PostsServiceResult<CommentResponse>.Failure(accessError);
        }

        if (parentCommentId is not null)
        {
            var parent = await repository.FindActiveCommentAsync(parentCommentId.Value, cancellationToken);
            if (parent is null)
            {
                return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.PARENT_COMMENT_NOT_FOUND);
            }

            if (parent.PostId != postId || parent.ParentCommentId is not null)
            {
                return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.INVALID_PARENT_COMMENT);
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
        return PostsServiceResult<CommentResponse>.Success(
            (await LoadCommentResponsesAsync([comment], actor.UserId, cancellationToken))[0]);
    }

    private async Task<PostsServiceResult<CommentResponse>> UpdateCommentCoreAsync(
        Guid actorUserId,
        Guid commentId,
        string content,
        CancellationToken cancellationToken = default)
    {
        var comment = await repository.FindActiveCommentForUpdateAsync(commentId, cancellationToken);
        if (comment is null)
        {
            return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.COMMENT_NOT_FOUND);
        }

        if (comment.AuthorUserId != actorUserId)
        {
            return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.FORBIDDEN);
        }

        if (!await postsRepository.ActivePostExistsAsync(comment.PostId, cancellationToken))
        {
            return PostsServiceResult<CommentResponse>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        comment.Update(content, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PostsServiceResult<CommentResponse>.Success(
            (await LoadCommentResponsesAsync([comment], actorUserId, cancellationToken))[0]);
    }

    private async Task<PostsServiceError> DeleteCommentCoreAsync(
        Guid actorUserId,
        Guid commentId,
        CancellationToken cancellationToken = default)
    {
        var comment = await repository.FindActiveCommentForUpdateAsync(commentId, cancellationToken);
        if (comment is null)
        {
            return PostsServiceError.COMMENT_NOT_FOUND;
        }

        if (comment.AuthorUserId != actorUserId &&
            !await pagePostAccessService.CanModerateCommentAsync(comment.PostId, actorUserId, cancellationToken))
        {
            return PostsServiceError.FORBIDDEN;
        }

        comment.Delete(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PostsServiceError.NONE;
    }

    private async Task<PostsServiceResult<PagedResponse<CommentResponse>>> GetCommentsCoreAsync(
        PostViewerContext? viewer,
        Guid postId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var post = await postsRepository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            return PostsServiceResult<PagedResponse<CommentResponse>>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        var query = await repository.QueryActivePostCommentsAsync(postId);
        var total = await query.CountAsync(cancellationToken);
        var comments = await query
            .OrderBy(comment => comment.CreatedAtUtc)
            .ThenBy(comment => comment.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return PostsServiceResult<PagedResponse<CommentResponse>>.Success(
            new PagedResponse<CommentResponse>(
                await LoadCommentResponsesAsync(comments, viewer?.UserId, cancellationToken), offset, limit, total));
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
        var authors = authorIds.Length == 0
            ? new Dictionary<Guid, CommentAuthorProfile>()
            : await (await postsRepository.QueryAuthorProfilesAsync(authorIds))
                .Select(profile => new CommentAuthorProfile(
                    profile.UserId,
                    PublicProfileHandle.From(profile.User.UserName),
                    profile.DisplayName,
                    UserProfileRoutes.AvatarUrl(profile.UserId, profile.AvatarMediaId)))
                .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        var missingAuthorIds = authorIds.Where(authorId => !authors.ContainsKey(authorId)).ToArray();
        var fallbackAuthorUsernames = missingAuthorIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await repository.LoadFallbackCommentAuthorHandlesAsync(missingAuthorIds, cancellationToken);
        var mentionRows = await (await repository.QueryCommentMentionsAsync(commentIds))
            .Select(mention => new ContentMentionRow(mention.CommentId, mention.MentionedUserId, mention.StartIndex, mention.Length))
            .ToListAsync(cancellationToken);
        var mentionedUserIds = mentionRows.Select(mention => mention.UserId).Distinct().ToArray();
        var profiles = mentionedUserIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await postsRepository.LoadMentionedProfilesAsync(mentionedUserIds, cancellationToken);
        var reactionRows = await (await repository.QueryReactionRowsAsync(commentIds))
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
            authors.TryGetValue(comment.AuthorUserId, out var author)
                ? PostsMapper.ToCommentAuthorResponse(author)
                : fallbackAuthorUsernames.TryGetValue(comment.AuthorUserId, out var username)
                    ? new CommentAuthorResponse(
                        comment.AuthorUserId, username, username.Length == 0 ? "Người dùng" : username, null)
                    : null)).ToList();
    }

    internal sealed record CommentAuthorProfile(Guid UserId, string Username, string DisplayName, string? AvatarUrl);
}
