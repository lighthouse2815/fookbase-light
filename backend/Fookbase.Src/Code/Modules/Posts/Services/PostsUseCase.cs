using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostsUseCase(
    PostsService postsService,
    PostCommentsService commentsService,
    PostReactionsService reactionsService,
    UserBlockService userBlockService,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    MediaService mediaService,
    MediaReadService mediaRead,
    PostMetadataService postMetadataService,
    MentionsService mentionsService,
    UserPrivacySettingsService privacySettingsService,
    FookbaseUnitOfWork unitOfWork)
{
    public async Task<PostResponse> CreateGroupPostAsync(
        Guid actorUserId,
        Guid groupId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default,
        string? textBackground = null)
    {
        if (!await groupPostAccessService.CanCreatePostAsync(groupId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_MEMBERSHIP_REQUIRED);
        }

        postsService.ValidatePostRequest(content, "public", mediaIds);

        await mediaService.ValidatePostMediaAsync(actorUserId, mediaIds, cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var post = await postsService.CreatePostInGroupAsync(
                actorUserId,
                groupId,
                content,
                mediaIds,
                cancellationToken,
                textBackground);

            await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);
            var refreshed = await RefreshPostAsync(actorUserId, post.Id, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return refreshed;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<PostResponse> CreatePostAsync(
        Guid actorUserId,
        CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = request.Content;
        var privacy = request.Privacy;
        var mediaIds = request.MediaIds ?? [];
        var textBackground = request.TextBackground;

        var effectivePrivacy = string.IsNullOrWhiteSpace(privacy)
            ? (await privacySettingsService.GetDefaultPostPrivacyAsync(actorUserId, cancellationToken)).ToApiName()
            : privacy;
        var parsedPrivacy = postsService.ValidatePostRequest(content, effectivePrivacy, mediaIds);

        await mediaService.ValidatePostMediaAsync(actorUserId, mediaIds, cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var post = await postsService.CreatePostAsync(
                actorUserId, content, parsedPrivacy, mediaIds, textBackground, cancellationToken);

            await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);
            var refreshed = await RefreshPostAsync(actorUserId, post.Id, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return refreshed;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<PostResponse> CreatePagePostAsync(
        Guid actorUserId,
        Guid pageId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        if (!await pagePostAccessService.CanCreatePostAsync(pageId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_POST_FORBIDDEN);
        }

        postsService.ValidatePostRequest(content, "public", mediaIds);

        await mediaService.ValidatePostMediaAsync(actorUserId, mediaIds, cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var post = await postsService.CreatePostInPageAsync(actorUserId, pageId, content, mediaIds, cancellationToken);

            await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);
            var refreshed = await RefreshPostAsync(actorUserId, post.Id, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return refreshed;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<PostResponse> UpdatePostAsync(
        Guid actorUserId,
        Guid postId,
        UpdatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = request.Content;
        var privacy = request.Privacy;
        var mediaIds = request.MediaIds ?? [];

        var parsedPrivacy = postsService.ValidatePostRequest(content, privacy, mediaIds);

        await postsService.EnsurePostOwnerAsync(actorUserId, postId, cancellationToken);

        await mediaService.ValidatePostMediaAsync(actorUserId, mediaIds, cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await postsService.UpdatePostAsync(
                actorUserId, postId, content, parsedPrivacy, mediaIds, cancellationToken);

            await postMetadataService.SynchronizeAsync(postId, actorUserId, cancellationToken);
            var refreshed = await RefreshPostAsync(actorUserId, postId, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return refreshed;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public Task DeletePostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        postsService.DeletePostAsync(actorUserId, postId, cancellationToken);

    public Task<PostResponse> SetPostPinnedAsync(
        Guid actorUserId,
        Guid postId,
        bool isPinned,
        CancellationToken cancellationToken = default) =>
        postsService.SetPostPinnedAsync(actorUserId, postId, isPinned, cancellationToken);

    public Task<ApplicationResult> DeletePostForModerationAsync(
        Guid postId,
        CancellationToken cancellationToken = default) =>
        postsService.DeletePostForModerationAsync(postId, cancellationToken);

    public async Task<PostResponse> GetPostAsync(
        Guid? viewerUserId,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        await postsService.GetPostAsync(
            await CreateViewerContextAsync(viewerUserId, cancellationToken), postId, cancellationToken);

    public async Task<PagedResponse<PostResponse>> GetFeedAsync(
        Guid viewerUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        await postsService.GetFeedAsync(
            await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken), offset, limit, cancellationToken);

    public async Task<PagedResponse<PostResponse>> GetUserPostsAsync(
        Guid? viewerUserId,
        Guid authorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        await postsService.GetUserPostsAsync(
            await CreateViewerContextAsync(viewerUserId, cancellationToken),
            authorUserId,
            offset,
            limit,
            cancellationToken);

    public async Task<PagedResponse<PostResponse>> SearchPostsAsync(
        Guid viewerUserId,
        string? query,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        await postsService.SearchPostsAsync(
            await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken),
            query,
            offset,
            limit,
            cancellationToken);

    public async Task<CommentResponse> CreateCommentAsync(
        Guid actorUserId,
        Guid postId,
        CreateCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var parentCommentId = request.ParentCommentId;
        var content = request.Content;

        var comment = await commentsService.CreateCommentAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken),
            postId,
            parentCommentId,
            content,
            cancellationToken);

        await mentionsService.SynchronizeCommentMentionsAsync(
            comment.Id, actorUserId, cancellationToken);
        return await RefreshedCommentAsync(comment.Id, actorUserId, comment, cancellationToken);
    }

    public async Task<CommentResponse> UpdateCommentAsync(
        Guid actorUserId,
        Guid commentId,
        UpdateCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = request.Content;

        var comment = await commentsService.UpdateCommentAsync(actorUserId, commentId, content, cancellationToken);

        await mentionsService.SynchronizeCommentMentionsAsync(commentId, actorUserId, cancellationToken);
        return await RefreshedCommentAsync(commentId, actorUserId, comment, cancellationToken);
    }

    public Task DeleteCommentAsync(
        Guid actorUserId,
        Guid commentId,
        CancellationToken cancellationToken = default) =>
        commentsService.DeleteCommentAsync(actorUserId, commentId, cancellationToken);

    public async Task<PagedResponse<CommentResponse>> GetCommentsAsync(
        Guid? viewerUserId,
        Guid postId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        await commentsService.GetCommentsAsync(
            await CreateViewerContextAsync(viewerUserId, cancellationToken),
            postId,
            offset,
            limit,
            cancellationToken);

    public async Task<PagedResponse<PostReactionResponse>> GetReactionsAsync(
        Guid actorUserId,
        Guid postId,
        string? reactionType,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var page = await reactionsService.GetReactionsAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken),
            postId,
            reactionType,
            offset,
            limit,
            cancellationToken);

        var statuses = await userBlockService.GetStatusesAsync(
            actorUserId,
            page.Items.Select(reaction => reaction.UserId).ToArray(),
            cancellationToken);
        var items = page.Items.Select(reaction =>
        {
            var status = statuses[reaction.UserId];
            return reaction with
            {
                RelationshipStatus = status.Status,
                RelationshipRequestId = status.RequestId
            };
        }).ToList();
        return new PagedResponse<PostReactionResponse>(items, page.Offset, page.Limit, page.Total);
    }

    public async Task<PostResponse> SetReactionAsync(
        Guid actorUserId,
        Guid postId,
        SetReactionRequest request,
        CancellationToken cancellationToken = default) =>
        await reactionsService.SetReactionAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken),
            postId,
            request.Type,
            cancellationToken);

    public async Task<PostResponse> RemoveReactionAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        await reactionsService.RemoveReactionAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken), postId, cancellationToken);

    public async Task<CommentResponse> SetCommentReactionAsync(
        Guid actorUserId,
        Guid commentId,
        SetReactionRequest request,
        CancellationToken cancellationToken = default) =>
        await reactionsService.SetCommentReactionAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken),
            commentId,
            request.Type,
            cancellationToken);

    public async Task<CommentResponse> RemoveCommentReactionAsync(
        Guid actorUserId,
        Guid commentId,
        CancellationToken cancellationToken = default) =>
        await reactionsService.RemoveCommentReactionAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken),
            commentId,
            cancellationToken);

    public async Task<MediaAccessResponse> GetMediaAccessAsync(
        Guid actorUserId,
        Guid postId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        await postsService.AuthorizeMediaAccessAsync(
            await CreateRequiredViewerContextAsync(actorUserId, cancellationToken), postId, mediaId, cancellationToken);

        var readUrl = await mediaRead.FindReadUrlAsync(mediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.MEDIA_UNAVAILABLE);

        return PostsMapper.ToMediaAccessResponse(readUrl);
    }

    private async Task<PostViewerContext?> CreateViewerContextAsync(
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (viewerUserId is null)
        {
            return null;
        }

        return await CreateRequiredViewerContextAsync(viewerUserId.Value, cancellationToken);
    }

    private async Task<PostViewerContext> CreateRequiredViewerContextAsync(
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        var relationships = await userBlockService.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        return new PostViewerContext(
            viewerUserId,
            relationships.FriendUserIds,
            relationships.BlockedUserIds);
    }

    private async Task<PostResponse> RefreshPostAsync(
        Guid viewerUserId,
        Guid postId,
        CancellationToken cancellationToken) =>
        await postsService.GetPostAsync(
            await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken),
            postId,
            cancellationToken);

    private async Task<CommentResponse> RefreshedCommentAsync(
        Guid commentId,
        Guid viewerUserId,
        CommentResponse fallback,
        CancellationToken cancellationToken)
    {
        var refreshed = await commentsService.GetCommentResponseAsync(commentId, viewerUserId, cancellationToken);
        return refreshed ?? fallback;
    }
}
