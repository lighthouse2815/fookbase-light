using Fookbase.Api.Modules.Posts.Mappers;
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
    PhotosService photosService,
    MediaService mediaService,
    PostMetadataService postMetadataService,
    TimeProvider timeProvider,
    PostsOptions options)
{
    private const int MaximumLimit = 100;
    private static readonly HashSet<string> TextBackgrounds =
        ["purple", "pink", "midnight", "sunset", "ocean", "neon"];

    public async Task<ApplicationResult<PostResponse>> CreatePostAsync(
        Guid actorUserId,
        string content,
        string privacy,
        IReadOnlyList<Guid> mediaIds,
        string? textBackground = null,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidatePostRequest(content, privacy, mediaIds);
        if (!validation.Succeeded)
        {
            return ApplicationResult<PostResponse>.Failure(validation.Error!);
        }

        TryParsePrivacy(privacy, out var parsedPrivacy);

        var textBackgroundError = ValidateTextBackground(textBackground, content, mediaIds);
        if (textBackgroundError is not null)
        {
            return ApplicationResult<PostResponse>.Failure(textBackgroundError);
        }

        return (await CreatePostCoreAsync(
            actorUserId,
            content,
            parsedPrivacy,
            mediaIds,
            cancellationToken,
            textBackground: textBackground)).ToApplicationResult();
    }

    public async Task<ApplicationResult<PostResponse>> CreatePostInGroupAsync(
        Guid actorUserId,
        Guid groupId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default,
        string? textBackground = null)
    {
        var validation = ValidatePostRequest(content, "public", mediaIds);
        if (!validation.Succeeded)
        {
            return ApplicationResult<PostResponse>.Failure(validation.Error!);
        }

        var textBackgroundError = ValidateTextBackground(textBackground, content, mediaIds);
        if (textBackgroundError is not null)
        {
            return ApplicationResult<PostResponse>.Failure(textBackgroundError);
        }

        return (await CreatePostInContainerCoreAsync(
            actorUserId,
            content,
            PostPrivacy.PUBLIC,
            PostContainerType.GROUP,
            groupId,
            mediaIds,
            cancellationToken,
            textBackground: textBackground)).ToApplicationResult();
    }

    internal async Task<PostResponse> CreatePostInEventAsync(
        Guid actorUserId,
        Guid eventId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        var mediaValidation = await mediaService.ValidatePostMediaAsync(
            actorUserId,
            mediaIds,
            cancellationToken);
        if (!mediaValidation.Succeeded)
            throw new BusinessException(mediaValidation.Error!);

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

    public async Task<ApplicationResult<PostResponse>> UpdatePostAsync(
        Guid actorUserId,
        Guid postId,
        string content,
        string privacy,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidatePostRequest(content, privacy, mediaIds);
        if (!validation.Succeeded)
        {
            return ApplicationResult<PostResponse>.Failure(validation.Error!);
        }

        TryParsePrivacy(privacy, out var parsedPrivacy);

        return (await UpdatePostCoreAsync(
            actorUserId,
            postId,
            content,
            parsedPrivacy,
            mediaIds,
            cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult> DeletePostAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        (await DeletePostCoreAsync(actorUserId, postId, cancellationToken)).ToApplicationResult();

    public async Task<ApplicationResult> DeletePostForModerationAsync(
        Guid postId,
        CancellationToken cancellationToken = default) =>
        (await DeletePostCoreAsync(null, postId, cancellationToken)).ToApplicationResult();

    public async Task<ApplicationResult<PostResponse>> SetPostPinnedAsync(
        Guid actorUserId,
        Guid postId,
        bool isPinned,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            return ApplicationResult<PostResponse>.Failure(PostsServiceError.POST_NOT_FOUND.ToApplicationError());
        }

        if (post.AuthorUserId != actorUserId || post.ContainerType != PostContainerType.PROFILE)
        {
            return ApplicationResult<PostResponse>.Failure(PostsServiceError.FORBIDDEN.ToApplicationError());
        }

        if (isPinned)
        {
            await repository.ClearOtherPinnedPostsAsync(actorUserId, postId, cancellationToken);
        }

        post.SetPinned(isPinned);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<PostResponse>.Success(
            (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0]);
    }

    public ApplicationResult ValidatePostRequest(
        string content,
        string privacy,
        IReadOnlyList<Guid> mediaIds)
    {
        var error = ValidatePost(content, mediaIds);
        if (error is not null)
        {
            return ApplicationResult.Failure(error);
        }

        return TryParsePrivacy(privacy, out _)
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(InvalidPrivacy());
    }

    private static ApplicationError? ValidateTextBackground(
        string? textBackground,
        string content,
        IReadOnlyList<Guid> mediaIds) =>
        !string.IsNullOrWhiteSpace(textBackground) &&
        (!TextBackgrounds.Contains(textBackground) || mediaIds.Count > 0 || string.IsNullOrWhiteSpace(content))
            ? new ApplicationError(
                "invalid_text_background",
                "Text backgrounds require a text-only post and a supported background.",
                ApplicationErrorType.VALIDATION)
            : null;

    public async Task<ApplicationResult> EnsurePostOwnerAsync(
        Guid actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken);
        if (post is null)
        {
            return ApplicationResult.Failure(PostsServiceError.POST_NOT_FOUND.ToApplicationError());
        }

        if (post.ContainerType == PostContainerType.PAGE)
        {
            return await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId, cancellationToken)
                ? ApplicationResult.Success()
                : ApplicationResult.Failure(PostsServiceError.FORBIDDEN.ToApplicationError());
        }

        return post.AuthorUserId == actorUserId
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(PostsServiceError.FORBIDDEN.ToApplicationError());
    }

    public async Task<ApplicationResult<PostResponse>> GetPostAsync(
        PostViewerContext? viewer,
        Guid postId,
        CancellationToken cancellationToken = default) =>
        (await GetPostCoreAsync(viewer, postId, cancellationToken)).ToApplicationResult();

    public async Task<ApplicationResult<PagedResponse<PostResponse>>> GetFeedAsync(
        PostViewerContext viewer,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var error = ValidatePagination(offset, limit);
        if (error is not null)
        {
            return ApplicationResult<PagedResponse<PostResponse>>.Failure(error);
        }

        return (await GetFeedCoreAsync(viewer, offset, limit, cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult<PagedResponse<PostResponse>>> GetUserPostsAsync(
        PostViewerContext? viewer,
        Guid authorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var error = ValidatePagination(offset, limit);
        if (error is not null)
        {
            return ApplicationResult<PagedResponse<PostResponse>>.Failure(error);
        }

        return (await GetUserPostsCoreAsync(
            viewer,
            authorUserId,
            offset,
            limit,
            cancellationToken)).ToApplicationResult();
    }

    public async Task<ApplicationResult<PagedResponse<PostResponse>>> SearchPostsAsync(
        PostViewerContext viewer,
        string? query,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var error = ValidatePagination(offset, limit);
        if (error is not null)
        {
            return ApplicationResult<PagedResponse<PostResponse>>.Failure(error);
        }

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
        return ApplicationResult<PagedResponse<PostResponse>>.Success(
            new PagedResponse<PostResponse>(responses, offset, limit, total));
    }

    public async Task<ApplicationResult> AuthorizeMediaAccessAsync(
        PostViewerContext viewer, Guid postId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var access = await AuthorizeMediaAccessCoreAsync(viewer, postId, mediaId, cancellationToken);
        return access.ToApplicationResult();
    }

    private static bool TryParsePrivacy(string privacy, out PostPrivacy parsedPrivacy) =>
        EnumText.TryParse(privacy, true, out parsedPrivacy) && Enum.IsDefined(parsedPrivacy);

    private static ApplicationError InvalidPrivacy() =>
        new(
            "invalid_post_privacy",
            "Post privacy must be one of: public, friends, onlyMe.",
            ApplicationErrorType.VALIDATION);

    private ApplicationError? ValidatePost(string? content, IReadOnlyList<Guid> mediaIds)
    {
        if (string.IsNullOrWhiteSpace(content) && mediaIds.Count == 0)
            return new ApplicationError("empty_post", "A post requires content or media.", ApplicationErrorType.VALIDATION);
        if ((content?.Trim().Length ?? 0) > 10_000)
            return new ApplicationError("invalid_post_content",
                "Post content cannot exceed 10000 characters.", ApplicationErrorType.VALIDATION);
        if (mediaIds.Count > options.MaximumAttachments)
            return new ApplicationError("too_many_attachments",
                $"A post can contain at most {options.MaximumAttachments} media attachments.", ApplicationErrorType.VALIDATION);
        if (mediaIds.Count != mediaIds.Distinct().Count())
            return new ApplicationError("duplicate_attachment", "Media attachments cannot be duplicated.", ApplicationErrorType.VALIDATION);
        return null;
    }

    internal static ApplicationError? ValidatePagination(int offset, int limit)
    {
        if (offset < 0 || limit < 1 || limit > MaximumLimit)
        {
            return new ApplicationError(
                ErrorCode.INVALID_PAGINATION,
                $"Offset must be non-negative and limit must be between 1 and {MaximumLimit}.",
                ApplicationErrorType.VALIDATION);
        }

        return null;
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

    public async Task<PostsServiceResult<PostResponse>> CreatePostCoreAsync(
        Guid authorUserId,
        string content,
        PostPrivacy privacy,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default,
        bool addToTimelinePhotos = true,
        string? textBackground = null)
    {
        return await CreatePostInContainerCoreAsync(
            authorUserId,
            content,
            privacy,
            PostContainerType.PROFILE,
            authorUserId,
            mediaIds,
            cancellationToken,
            addToTimelinePhotos,
            textBackground);
    }

    public async Task<PostsServiceResult<PostResponse>> CreatePostInContainerCoreAsync(
        Guid authorUserId,
        string content,
        PostPrivacy privacy,
        PostContainerType containerType,
        Guid containerId,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default,
        bool addToTimelinePhotos = true,
        string? textBackground = null)
    {
        var post = await CreatePostInContainerAsync(
            authorUserId,
            content,
            privacy,
            containerType,
            containerId,
            mediaIds,
            cancellationToken,
            addToTimelinePhotos,
            textBackground);
        return PostsServiceResult<PostResponse>.Success(PostsMapper.ToEmptyPostResponse(post, mediaIds));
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
                await photosService.AddSystemMediaAsync(authorUserId, PhotoAlbumType.TIMELINE_PHOTOS, mediaId, cancellationToken);
            }
        }
        return post;
    }

    public async Task<ApplicationResult<PostResponse>> CreatePostInPageAsync(
        Guid actorUserId,
        Guid pageId,
        string content,
        IReadOnlyList<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidatePostRequest(content, "public", mediaIds);
        if (!validation.Succeeded)
        {
            return ApplicationResult<PostResponse>.Failure(validation.Error!);
        }

        var result = await CreatePostInContainerCoreAsync(actorUserId, content, PostPrivacy.PUBLIC,
            PostContainerType.PAGE, pageId, mediaIds, cancellationToken);
        if (!result.Succeeded)
        {
            return result.ToApplicationResult();
        }

        var post = await repository.QueryPosts().SingleAsync(post => post.Id == result.Value!.Id, cancellationToken);
        return ApplicationResult<PostResponse>.Success(
            (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0]);
    }

    public async Task<PostsServiceResult<PostResponse>> UpdatePostCoreAsync(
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
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        var canManagePagePost = post.ContainerType == PostContainerType.PAGE &&
            await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId, cancellationToken);
        if (post.AuthorUserId != actorUserId && !canManagePagePost)
        {
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.FORBIDDEN);
        }

        if (post.PostType != PostType.STANDARD)
        {
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.INVALID_POST_TYPE);
        }

        var isProfileMediaUpdate = Post.IsProfileMediaUpdateContent(post.Content);

        if (post.ContainerType == PostContainerType.GROUP &&
            !await groupPostAccessService.CanCreatePostAsync(
                post.ContainerId,
                actorUserId,
                cancellationToken))
        {
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.FORBIDDEN);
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
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.PROFILE_MEDIA_POST_NOT_EDITABLE);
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
        return PostsServiceResult<PostResponse>.Success(
            (await postResponses.LoadResponsesAsync([post], actorUserId, cancellationToken))[0]);
    }

    public async Task<PostsServiceError> DeletePostCoreAsync(
        Guid? actorUserId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            return PostsServiceError.POST_NOT_FOUND;
        }

        var canManagePagePost = actorUserId is not null && post.ContainerType == PostContainerType.PAGE &&
            await pagePostAccessService.CanCreatePostAsync(post.ContainerId, actorUserId.Value, cancellationToken);
        if (actorUserId is not null && post.AuthorUserId != actorUserId && !canManagePagePost)
        {
            return PostsServiceError.FORBIDDEN;
        }

        if (actorUserId is not null &&
            post.ContainerType == PostContainerType.GROUP &&
            !await groupPostAccessService.CanCreatePostAsync(
                post.ContainerId,
                actorUserId.Value,
                cancellationToken))
        {
            return PostsServiceError.FORBIDDEN;
        }

        var now = timeProvider.GetUtcNow();
        var attachments = await repository.LoadPostMediaForUpdateAsync(postId, cancellationToken);
        post.Delete(now);

        foreach (var attachment in attachments)
        {
            await postMediaRepository.DeleteAsync(attachment, cancellationToken: cancellationToken);
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PostsServiceError.NONE;
    }

    public async Task<PostsServiceResult<PostResponse>> GetPostCoreAsync(
        PostViewerContext? viewer,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            return PostsServiceResult<PostResponse>.Failure(PostsServiceError.POST_NOT_FOUND);
        }

        return PostsServiceResult<PostResponse>.Success(
            (await postResponses.LoadResponsesAsync([post], viewer?.UserId, cancellationToken))[0]);
    }

    public async Task<PostsServiceResult<PagedResponse<PostResponse>>> GetFeedCoreAsync(
        PostViewerContext viewer,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = postAccess.VisiblePosts(viewer);
        var total = await query.CountAsync(cancellationToken);
        var posts = await query
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var items = await postResponses.LoadResponsesAsync(posts, viewer.UserId, cancellationToken);
        return PostsServiceResult<PagedResponse<PostResponse>>.Success(
            new PagedResponse<PostResponse>(items, offset, limit, total));
    }

    public async Task<PostsServiceResult<PagedResponse<PostResponse>>> GetUserPostsCoreAsync(
        PostViewerContext? viewer,
        Guid authorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = postAccess.VisiblePosts(viewer)
            .Where(post => post.ContainerType == PostContainerType.PROFILE && post.AuthorUserId == authorUserId);
        var total = await query.CountAsync(cancellationToken);
        var posts = await query
            .OrderByDescending(post => post.IsPinned)
            .ThenByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var items = await postResponses.LoadResponsesAsync(posts, viewer?.UserId, cancellationToken);
        return PostsServiceResult<PagedResponse<PostResponse>>.Success(
            new PagedResponse<PostResponse>(items, offset, limit, total));
    }

    public async Task<PostsServiceError> AuthorizeMediaAccessCoreAsync(
        PostViewerContext viewer, Guid postId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var post = await repository.FindActivePostAsync(postId, cancellationToken);
        if (post is null || !await postAccess.CanViewPostAsync(post, viewer, cancellationToken))
        {
            return PostsServiceError.POST_NOT_FOUND;
        }
        return await repository.HasPostMediaAsync(postId, mediaId, cancellationToken)
            ? PostsServiceError.NONE
            : PostsServiceError.MEDIA_NOT_ATTACHED;
    }
}
