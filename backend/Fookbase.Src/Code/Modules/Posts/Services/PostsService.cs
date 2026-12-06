using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.Config;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Services;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostsService(
    PostsRepository repository,
    IRepository<PostMedia> postMediaRepository,
    FookbaseUnitOfWork unitOfWork,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    AlbumMediaService albumMediaService,
    MediaService mediaService,
    PostMetadataService postMetadataService,
    TimeProvider timeProvider,
    PostsOptions options)
{
    private const int MaximumLimit = 100;
    private static readonly HashSet<string> TextBackgrounds =
        ["purple", "pink", "midnight", "sunset", "ocean", "neon"];

    internal Task<Post> CreatePostAsync(
        Guid actorUserId,
        string content,
        PostPrivacy privacy,
        IReadOnlyList<Guid> mediaIds,
        string? textBackground,
        CancellationToken cancellationToken)
    {
        ValidateTextBackground(textBackground, content, mediaIds);
        return CreatePostInContainerAsync(
            actorUserId,
            content,
            privacy,
            PostContainerType.PROFILE,
            actorUserId,
            mediaIds,
            cancellationToken,
            addToTimelinePhotos: true,
            textBackground: textBackground);
    }

    internal Task<Post> CreatePostInGroupAsync(
        Guid actorUserId,
        Guid groupId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken,
        string? textBackground)
    {
        ValidateTextBackground(textBackground, content, mediaIds);
        return CreatePostInContainerAsync(
            actorUserId,
            content,
            PostPrivacy.PUBLIC,
            PostContainerType.GROUP,
            groupId,
            mediaIds,
            cancellationToken,
            addToTimelinePhotos: false,
            textBackground: textBackground);
    }

    internal async Task<PostResponse> CreatePostInEventAsync(
        Guid actorUserId,
        Guid eventId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        await mediaService.ValidatePostMediaAsync(
            actorUserId,
            mediaIds,
            cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var post = await CreatePostInContainerAsync(
            actorUserId,
            content,
            PostPrivacy.PUBLIC,
            PostContainerType.EVENT,
            eventId,
            mediaIds,
            cancellationToken,
            addToTimelinePhotos: false);
        await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0];
    }

    internal async Task DeletePostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        if (!await DeletePostCoreAsync(actorUserId, postId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }
    }

    public async Task<ApplicationResult> DeletePostForModerationAsync(
        Guid postId,
        CancellationToken cancellationToken = default) =>
        await DeletePostCoreAsync(null, postId, cancellationToken)
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(new ApplicationError(ErrorCode.POST_NOT_FOUND));

    internal async Task<PostResponse> SetPostPinnedAsync(
        Guid actorUserId,
        Guid postId,
        bool isPinned,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        if (post.AuthorUserId != actorUserId || post.ContainerType != PostContainerType.PROFILE)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (isPinned)
        {
            await repository.ClearOtherPinnedPostsAsync(actorUserId, postId, cancellationToken);
        }

        post.SetPinned(isPinned);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0];
    }

    internal PostPrivacy ValidatePostRequest(
        string content,
        string privacy,
        IReadOnlyList<Guid> mediaIds)
    {
        if (string.IsNullOrWhiteSpace(content) && mediaIds.Count == 0)
        {
            throw new BusinessException(ErrorCode.EMPTY_POST);
        }

        if ((content?.Trim().Length ?? 0) > 10_000)
        {
            throw new BusinessException(ErrorCode.INVALID_POST_CONTENT);
        }

        if (mediaIds.Count > options.MaximumAttachments)
        {
            throw new BusinessException(ErrorCode.TOO_MANY_ATTACHMENTS with
            {
                Message = $"Một bài viết chỉ được đính kèm tối đa {options.MaximumAttachments} tệp."
            });
        }

        if (mediaIds.Count != mediaIds.Distinct().Count())
        {
            throw new BusinessException(ErrorCode.DUPLICATE_ATTACHMENT);
        }

        if (!EnumText.TryParse<PostPrivacy>(privacy, true, out var parsedPrivacy) || !Enum.IsDefined(parsedPrivacy))
        {
            throw new BusinessException(ErrorCode.INVALID_POST_PRIVACY);
        }

        return parsedPrivacy;
    }

    private static void ValidateTextBackground(
        string? textBackground,
        string content,
        IReadOnlyList<Guid> mediaIds)
    {
        if (!string.IsNullOrWhiteSpace(textBackground) &&
            (!TextBackgrounds.Contains(textBackground) || mediaIds.Count > 0 || string.IsNullOrWhiteSpace(content)))
        {
            throw new BusinessException(ErrorCode.INVALID_TEXT_BACKGROUND);
        }
    }

    internal async Task EnsurePostOwnerAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        var canManage = post.ContainerType == PostContainerType.PAGE
            ? await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId, cancellationToken)
            : post.AuthorUserId == actorUserId;
        if (!canManage)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }
    }

    internal async Task<PagedResponse<PostResponse>> SearchPostsAsync(
        PostViewerContext viewer,
        string? query,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ValidatePagination(offset, limit);

        var normalizedQuery = query?.Trim().ToLowerInvariant();
        var posts = postAccess.VisiblePosts(viewer);
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            posts = posts.Where(post => post.Content.ToLower().Contains(normalizedQuery));
        }

        var total = await posts.CountAsync(cancellationToken);
        var items = await posts
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var responses = await postResponses.LoadResponsesAsync(items, viewer.UserId, cancellationToken);
        return new PagedResponse<PostResponse>(responses, offset, limit, total);
    }

    internal static void ValidatePagination(int offset, int limit)
    {
        if (offset < 0 || limit < 1 || limit > MaximumLimit)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGINATION with
            {
                Message = $"Vị trí bắt đầu phải từ 0 trở lên và số mục mỗi trang phải từ 1 đến {MaximumLimit}."
            });
        }
    }

    internal async Task CreateImageUpdatePostAsync(
        Guid authorUserId,
        string content,
        PostPrivacy privacy,
        PostContainerType containerType,
        Guid containerId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var post = await CreatePostInContainerAsync(
            authorUserId,
            content,
            privacy,
            containerType,
            containerId,
            [mediaId],
            cancellationToken,
            addToTimelinePhotos: false);
        await postMetadataService.SynchronizeAsync(post.Id, authorUserId, cancellationToken);
    }

    private async Task<Post> CreatePostInContainerAsync(
        Guid authorUserId,
        string content,
        PostPrivacy privacy,
        PostContainerType containerType,
        Guid containerId,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken,
        bool addToTimelinePhotos,
        string? textBackground = null)
    {
        var now = timeProvider.GetUtcNow();
        var post = new Post(
            Guid.NewGuid(),
            authorUserId,
            content,
            privacy,
            containerType,
            containerId,
            now);
        post.SetTextBackground(textBackground);

        await repository.InsertAsync(post, cancellationToken: cancellationToken);
        for (var index = 0; index < mediaIds.Count; index++)
        {
            await postMediaRepository.InsertAsync(
                new PostMedia(post.Id, mediaIds[index], index), cancellationToken: cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (addToTimelinePhotos && containerType == PostContainerType.PROFILE && post.PostType == PostType.STANDARD)
        {
            foreach (var mediaId in mediaIds)
            {
                await albumMediaService.AddSystemMediaAsync(authorUserId, PhotoAlbumType.TIMELINE_PHOTOS, mediaId, cancellationToken);
            }
        }
        return post;
    }

    internal Task<Post> CreatePostInPageAsync(
        Guid actorUserId,
        Guid pageId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken) =>
        CreatePostInContainerAsync(
            actorUserId, content, PostPrivacy.PUBLIC, PostContainerType.PAGE, pageId, mediaIds, cancellationToken,
            addToTimelinePhotos: false);

    internal async Task UpdatePostAsync(
        Guid actorUserId,
        Guid postId,
        string content,
        PostPrivacy privacy,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        var canManagePagePost = post.ContainerType == PostContainerType.PAGE &&
            await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId, cancellationToken);
        if (post.AuthorUserId != actorUserId && !canManagePagePost)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (post.PostType != PostType.STANDARD)
        {
            throw new BusinessException(ErrorCode.INVALID_POST_TYPE);
        }

        var isProfileMediaUpdate = Post.IsProfileMediaUpdateContent(post.Content);

        if (post.ContainerType == PostContainerType.GROUP &&
            !await groupPostAccessService.CanCreatePostAsync(
                post.ContainerId,
                actorUserId,
                cancellationToken))
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (post.ContainerType == PostContainerType.PAGE)
        {
            privacy = PostPrivacy.PUBLIC;
        }

        var now = timeProvider.GetUtcNow();
        var mediaOrder = mediaIds.Select((id, index) => new { id, index })
            .ToDictionary(x => x.id, x => x.index);
        var existingMedia = await repository.LoadPostMediaForUpdateAsync(postId, cancellationToken);
        if (isProfileMediaUpdate &&
            (!string.Equals(content, post.Content, StringComparison.Ordinal) ||
             !existingMedia.OrderBy(item => item.SortOrder).Select(item => item.MediaId).SequenceEqual(mediaIds)))
        {
            throw new BusinessException(ErrorCode.PROFILE_MEDIA_POST_NOT_EDITABLE);
        }
        var removed = existingMedia.Where(x => !mediaIds.Contains(x.MediaId)).ToList();
        var added = mediaIds.Where(id => existingMedia.All(x => x.MediaId != id)).ToList();
        post.Update(content, privacy, now);

        foreach (var item in removed)
        {
            await postMediaRepository.DeleteAsync(item, cancellationToken: cancellationToken);
        }
        foreach (var mediaId in added)
        {
            var order = mediaOrder[mediaId];
            await postMediaRepository.InsertAsync(
                new PostMedia(post.Id, mediaId, order), cancellationToken: cancellationToken);
        }
        foreach (var item in existingMedia.Except(removed))
            item.ChangeSortOrder(mediaOrder[item.MediaId]);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> DeletePostCoreAsync(
        Guid? actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            return false;
        }

        var canManagePagePost = actorUserId is not null && post.ContainerType == PostContainerType.PAGE &&
            await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId.Value, cancellationToken);
        if (actorUserId is not null && post.AuthorUserId != actorUserId && !canManagePagePost)
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        if (actorUserId is not null &&
            post.ContainerType == PostContainerType.GROUP &&
            !await groupPostAccessService.CanCreatePostAsync(
                post.ContainerId,
                actorUserId.Value,
                cancellationToken))
        {
            throw new BusinessException(ErrorCode.FORBIDDEN);
        }

        var now = timeProvider.GetUtcNow();
        var attachments = await repository.LoadPostMediaForUpdateAsync(postId, cancellationToken);
        post.Delete(now);

        foreach (var attachment in attachments)
        {
            await postMediaRepository.DeleteAsync(attachment, cancellationToken: cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    internal async Task<PostResponse> GetPostAsync(
        PostViewerContext? viewer,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }

        return (await postResponses.LoadResponsesAsync([post], viewer?.UserId, cancellationToken))[0];
    }

    internal async Task<PagedResponse<PostResponse>> GetFeedAsync(
        PostViewerContext viewer,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ValidatePagination(offset, limit);
        var query = postAccess.VisiblePosts(viewer);
        var total = await query.CountAsync(cancellationToken);
        var posts = await query
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var items = await postResponses.LoadResponsesAsync(posts, viewer.UserId, cancellationToken);
        return new PagedResponse<PostResponse>(items, offset, limit, total);
    }

    internal async Task<PagedResponse<PostResponse>> GetUserPostsAsync(
        PostViewerContext? viewer,
        Guid authorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ValidatePagination(offset, limit);
        var query = PostVisibility.ApplyDirectAccess(repository.QueryPosts(), viewer)
            .Where(post => post.AuthorUserId == authorUserId &&
                (post.PostType == PostType.STANDARD || post.PostType == PostType.REEL));
        var total = await query.CountAsync(cancellationToken);
        var posts = await query
            .OrderByDescending(post => post.IsPinned)
            .ThenByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var items = await postResponses.LoadResponsesAsync(posts, viewer?.UserId, cancellationToken);
        return new PagedResponse<PostResponse>(items, offset, limit, total);
    }

    internal async Task AuthorizeMediaAccessAsync(
        PostViewerContext viewer, Guid postId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            throw new BusinessException(ErrorCode.POST_NOT_FOUND);
        }
        if (!await repository.HasPostMediaAsync(postId, mediaId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.MEDIA_NOT_ATTACHED);
        }
    }
}
