using Fookbase.Api.Modules.Pages.Mappers;
using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Pages.Common;
using Fookbase.Api.Modules.Pages.DTOs.Requests;
using Fookbase.Api.Modules.Pages.DTOs.Responses;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Pages.Common.PagePagination;

namespace Fookbase.Api.Modules.Pages.Services;

public sealed class PagesService(
    PagesRepository pagesRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    PagePostAccessService pagePostAccessService,
    MediaService mediaService,
    MediaReadService mediaReadService,
    PostsUseCase postsUseCase,
    PostResponseLoader postResponseLoader)
{
    private static readonly ISet<string> ReservedUsernames = new HashSet<string>(StringComparer.Ordinal)
    {
        "admin", "api", "auth", "feed", "groups", "health", "media", "messages", "pages", "posts",
        "reels", "settings", "stories", "support", "system", "users"
    };

    public async Task<PageResponse> CreateAsync(Guid actorUserId, CreatePageRequest request,
        CancellationToken cancellationToken = default)
    {
        var username = ValidatePage(request.Name, request.Username, request.Category, request.Bio);

        try
        {
            await using var transaction = request.AvatarMediaId is not null || request.CoverMediaId is not null
                ? await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken)
                : null;
            await ValidatePageImagesAsync(actorUserId, request.AvatarMediaId, request.CoverMediaId, cancellationToken);

            var now = DateTimeOffset.UtcNow;
            var page = new Page(Guid.NewGuid(), request.Name, username, request.Category, request.Bio, actorUserId, now,
                request.AvatarMediaId, request.CoverMediaId);
            await pagesRepository.InsertAsync(page, cancellationToken: cancellationToken);
            pagesRepository.AddPageMember(new PageMember(page.Id, actorUserId, PageRole.OWNER, now));
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return PagesMapper.ToPageResponse(page, page.FollowerCount, false, PageRole.OWNER);
        }
        catch (DbUpdateException)
        {
            throw new BusinessException(ErrorCode.PAGE_USERNAME_TAKEN);
        }
    }

    public async Task<PageResponse> GetAsync(string idOrUsername, Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var page = await FindPageAsync(idOrUsername, cancellationToken);
        if (page is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        var role = viewerUserId is null ? null : await pagePostAccessService.GetRoleAsync(page.Id, viewerUserId.Value, cancellationToken);
        if (page.Status != PageStatus.PUBLISHED && role is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        return await ToResponseAsync(page, viewerUserId, role, cancellationToken);
    }

    public async Task<PageResponse> UpdateAsync(Guid actorUserId, Guid pageId, UpdatePageRequest request,
        CancellationToken cancellationToken = default)
    {
        var username = ValidatePage(request.Name, request.Username, request.Category, request.Bio);

        var page = await pagesRepository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        var role = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (role is not (PageRole.OWNER or PageRole.ADMIN))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        try
        {
            page.Update(request.Name, username, request.Category, request.Bio, DateTimeOffset.UtcNow);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return await ToResponseAsync(page, actorUserId, role, cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new BusinessException(ErrorCode.PAGE_USERNAME_TAKEN);
        }
    }

    public async Task<PageResponse> SetMediaAsync(Guid actorUserId, Guid pageId, SetPageMediaRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = await pagesRepository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        var role = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (role is not (PageRole.OWNER or PageRole.ADMIN))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        var newAvatarMediaId = request.RemoveAvatar ? null : request.AvatarMediaId;
        var newCoverMediaId = request.RemoveCover ? null : request.CoverMediaId;
        var avatarMediaId = request.RemoveAvatar ? null : newAvatarMediaId ?? page.AvatarMediaId;
        var coverMediaId = request.RemoveCover ? null : newCoverMediaId ?? page.CoverMediaId;
        await using (var transaction = newAvatarMediaId is not null || newCoverMediaId is not null
            ? await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken)
            : null)
        {
            await ValidatePageImagesAsync(actorUserId, newAvatarMediaId, newCoverMediaId, cancellationToken);
            page.SetMedia(avatarMediaId, coverMediaId, DateTimeOffset.UtcNow);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return await ToResponseAsync(page, actorUserId, role, cancellationToken);
    }

    private async Task ValidatePageImagesAsync(Guid actorUserId, Guid? avatarMediaId, Guid? coverMediaId,
        CancellationToken cancellationToken)
    {
        var mediaIds = new[] { avatarMediaId, coverMediaId }.OfType<Guid>().Distinct().Order();
        foreach (var mediaId in mediaIds)
        {
            await mediaService.ValidatePageImageForUpdateAsync(actorUserId, mediaId, cancellationToken);
        }
    }

    public async Task DeleteAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        var page = await pagesRepository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken) != PageRole.OWNER)
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        page.Delete(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<PageResponse> PublishAsync(Guid actorUserId, Guid pageId,
        CancellationToken cancellationToken = default) =>
        await ChangeStatusAsync(actorUserId, pageId, true, cancellationToken);

    public async Task<PageResponse> UnpublishAsync(Guid actorUserId, Guid pageId,
        CancellationToken cancellationToken = default) =>
        await ChangeStatusAsync(actorUserId, pageId, false, cancellationToken);

    public async Task FollowAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        var published = await pagesRepository.PublishedPageExistsAsync(pageId, cancellationToken);
        if (!published)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (!await pagesRepository.IsFollowingPageAsync(pageId, actorUserId, cancellationToken))
        {
            pagesRepository.AddPageFollower(new PageFollower(pageId, actorUserId, DateTimeOffset.UtcNow));
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task UnfollowAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        await pagesRepository.DeleteFollowerAsync(pageId, actorUserId, cancellationToken);
    }

    public async Task<PageCursorPageResponse<PageResponse>> GetMineAsync(Guid actorUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (createdAtUtc, id) = DecodeTimelineCursor(cursor);

        var query = pagesRepository.QueryJoinedPages(actorUserId);
        if (createdAtUtc is not null)
        {
            query = query.Where(page => page.CreatedAtUtc < createdAtUtc ||
                page.CreatedAtUtc == createdAtUtc && page.Id.CompareTo(id!.Value) < 0);
        }

        var pages = await query.OrderByDescending(page => page.CreatedAtUtc).ThenByDescending(page => page.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        return await ToCursorPageAsync(pages, actorUserId, limit, cancellationToken);
    }

    public async Task<PageCursorPageResponse<PageResponse>> GetFollowingAsync(Guid actorUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (followedAtUtc, id) = DecodeTimelineCursor(cursor);

        var query = from page in pagesRepository.QueryPages()
                    join follower in pagesRepository.QueryPageFollowers() on page.Id equals follower.PageId
                    where follower.UserId == actorUserId && page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED
                    select new { Page = page, follower.FollowedAtUtc };
        if (followedAtUtc is not null)
        {
            query = query.Where(item => item.FollowedAtUtc < followedAtUtc ||
                item.FollowedAtUtc == followedAtUtc && item.Page.Id.CompareTo(id!.Value) < 0);
        }

        var results = await query.OrderByDescending(item => item.FollowedAtUtc).ThenByDescending(item => item.Page.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var pages = results.Select(item => item.Page).ToList();
        return await ToCursorPageAsync(pages, actorUserId, limit, cancellationToken, results.Select(item => item.FollowedAtUtc).ToList());
    }

    public async Task<PageCursorPageResponse<PageResponse>> DiscoverAsync(string? queryText, string? cursor,
        int limit, Guid? viewerUserId, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (name, id) = DecodeNameCursor(cursor);

        var normalized = queryText?.Trim();
        var query = pagesRepository.QueryPublishedPages();
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            var pattern = $"%{normalized}%";
            query = query.Where(page => EF.Functions.ILike(page.Name, pattern) ||
                EF.Functions.ILike(page.Username, pattern) || EF.Functions.ILike(page.Category, pattern));
        }

        if (name is not null)
        {
            query = query.Where(page => string.Compare(page.Name, name) > 0 ||
                page.Name == name && page.Id.CompareTo(id!.Value) > 0);
        }

        var pages = await query.OrderBy(page => page.Name).ThenBy(page => page.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var visible = pages.Take(limit).ToList();
        var nextCursor = pages.Count > limit ? EncodeNameCursor(visible[^1]) : null;
        return new PageCursorPageResponse<PageResponse>(
            await ToResponsesAsync(visible, viewerUserId, cancellationToken), nextCursor);
    }

    public async Task<PageTimelineResponse> GetPostsAsync(Guid pageId, Guid? viewerUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (createdAtUtc, id) = DecodeTimelineCursor(cursor);

        if (!await pagePostAccessService.CanViewPageAsync(pageId, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        var query = pagesRepository.QueryPublishedPagePosts(pageId);
        if (createdAtUtc is not null)
        {
            query = query.Where(post => post.CreatedAtUtc < createdAtUtc ||
                post.CreatedAtUtc == createdAtUtc && post.Id.CompareTo(id!.Value) < 0);
        }

        var posts = await query.OrderByDescending(post => post.CreatedAtUtc).ThenByDescending(post => post.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var visible = posts.Take(limit).ToList();
        var next = posts.Count > limit ? EncodeTimelineCursor(visible[^1].CreatedAtUtc, visible[^1].Id) : null;
        return new PageTimelineResponse(
            await postResponseLoader.LoadResponsesAsync(visible, viewerUserId, cancellationToken), next);
    }

    public async Task<PostResponse> CreatePostAsync(Guid actorUserId, Guid pageId, CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await pagePostAccessService.CanCreatePostAsync(pageId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        return await postsUseCase.CreatePagePostAsync(
            actorUserId, pageId, request.Content, request.MediaIds ?? [], cancellationToken);
    }

    public async Task<MediaReadUrlResponse> GetMediaAsync(Guid pageId, PageMediaSlot slot, Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var page = await pagesRepository.FindActivePageAsync(pageId, cancellationToken);
        if (page is null || !await pagePostAccessService.CanViewPageAsync(pageId, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        var mediaId = slot == PageMediaSlot.AVATAR ? page.AvatarMediaId : page.CoverMediaId;
        if (mediaId is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        return await mediaReadService.FindReadUrlAsync(mediaId.Value, cancellationToken)
            ?? throw new BusinessException(ErrorCode.NOT_FOUND);
    }

    private async Task<PageResponse> ChangeStatusAsync(Guid actorUserId, Guid pageId, bool publish,
        CancellationToken cancellationToken)
    {
        var page = await pagesRepository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken) != PageRole.OWNER)
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        if (publish) page.Publish(DateTimeOffset.UtcNow);
        else page.Unpublish(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return await ToResponseAsync(page, actorUserId, PageRole.OWNER, cancellationToken);
    }

    private async Task<PageResponse> ToResponseAsync(Page page, Guid? viewerUserId, PageRole? role,
        CancellationToken cancellationToken)
    {
        var isFollowing = viewerUserId is not null && await pagesRepository.QueryPageFollowers().AnyAsync(follower =>
            follower.PageId == page.Id && follower.UserId == viewerUserId.Value, cancellationToken);
        return PagesMapper.ToPageResponse(page, page.FollowerCount, isFollowing, role);
    }

    private async Task<IReadOnlyList<PageResponse>> ToResponsesAsync(IReadOnlyList<Page> pages, Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (pages.Count == 0) return [];
        var ids = pages.Select(page => page.Id).ToArray();
        var following = viewerUserId is null ? new HashSet<Guid>() : (await pagesRepository.LoadFollowingAsync(viewerUserId.Value, ids, cancellationToken)).ToHashSet();
        var roles = viewerUserId is null ? new Dictionary<Guid, PageRole>() : await pagesRepository.LoadRolesAsync(viewerUserId.Value, ids, cancellationToken);
        return pages.Select(page => PagesMapper.ToPageResponse(page, page.FollowerCount, following.Contains(page.Id),
            roles.GetValueOrDefault(page.Id))).ToList();
    }

    private async Task<PageCursorPageResponse<PageResponse>> ToCursorPageAsync(IReadOnlyList<Page> pages, Guid viewerUserId,
        int limit, CancellationToken cancellationToken, IReadOnlyList<DateTimeOffset>? cursorDates = null)
    {
        var visible = pages.Take(limit).ToList();
        var responses = await ToResponsesAsync(visible, viewerUserId, cancellationToken);
        var nextCursor = pages.Count <= limit ? null : EncodeTimelineCursor(
            cursorDates is null ? visible[^1].CreatedAtUtc : cursorDates[limit - 1], visible[^1].Id);
        return new PageCursorPageResponse<PageResponse>(responses, nextCursor);
    }

    private async Task<Page?> FindPageAsync(string idOrUsername, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(idOrUsername, out var id))
        {
            return await pagesRepository.FindActivePageAsync(id, cancellationToken);
        }

        var username = idOrUsername.Trim().ToLowerInvariant();
        return await pagesRepository.FindActivePageByUsernameAsync(username, cancellationToken);
    }

    private static string ValidatePage(string name, string username, string category, string? bio)
    {
        try
        {
            var normalizedUsername = PageNormalization.NormalizeUsername(username);
            _ = PageNormalization.NormalizeName(name);
            _ = PageNormalization.NormalizeCategory(category);
            _ = PageNormalization.NormalizeBio(bio);
            if (ReservedUsernames.Contains(normalizedUsername))
            {
                throw new BusinessException(ErrorCode.RESERVED_PAGE_USERNAME);
            }
            return normalizedUsername;
        }
        catch (ArgumentException exception)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE with { Message = exception.Message });
        }
    }
}
