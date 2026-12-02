using Fookbase.Api.Modules.Pages.Mappers;
using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Pages.Common;
using Fookbase.Api.Modules.Pages.DTOs.Requests;
using Fookbase.Api.Modules.Pages.DTOs.Responses;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Pages.Common.PageErrors;
using static Fookbase.Api.Modules.Pages.Common.PagePagination;

namespace Fookbase.Api.Modules.Pages.Services;

public sealed class PagesService(
    PagesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    PagePostAccessService pagePostAccessService,
    MediaService mediaService,
    PostsUseCase postsUseCase,
    PostResponseLoader postResponses,
    TimeProvider timeProvider)
{
    private static readonly ISet<string> ReservedUsernames = new HashSet<string>(StringComparer.Ordinal)
    {
        "admin", "api", "auth", "feed", "groups", "health", "media", "messages", "pages", "posts",
        "reels", "settings", "stories", "support", "system", "users"
    };

    public async Task<ApplicationResult<PageResponse>> CreateAsync(Guid actorUserId, CreatePageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidatePage(request.Name, request.Username, request.Category, request.Bio, out var username, out var error))
        {
            return ApplicationResult<PageResponse>.Failure(error!);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            var page = new Page(Guid.NewGuid(), request.Name, username, request.Category, request.Bio, actorUserId, now);
            await repository.InsertAsync(page, cancellationToken: cancellationToken);
            repository.AddPageMember(new PageMember(page.Id, actorUserId, PageRole.OWNER, now));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult<PageResponse>.Success(await ToResponseAsync(page, actorUserId, PageRole.OWNER, cancellationToken));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return Conflict<PageResponse>("page_username_taken", "This Page username is already in use.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ApplicationResult<PageResponse>> GetAsync(string idOrUsername, Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var page = await FindPageAsync(idOrUsername, cancellationToken);
        if (page is null)
        {
            return NotFound<PageResponse>();
        }

        var role = viewerUserId is null ? null : await pagePostAccessService.GetRoleAsync(page.Id, viewerUserId.Value, cancellationToken);
        if (page.Status != PageStatus.PUBLISHED && role is null)
        {
            return NotFound<PageResponse>();
        }

        return ApplicationResult<PageResponse>.Success(await ToResponseAsync(page, viewerUserId, role, cancellationToken));
    }

    public async Task<ApplicationResult<PageResponse>> UpdateAsync(Guid actorUserId, Guid pageId, UpdatePageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidatePage(request.Name, request.Username, request.Category, request.Bio, out var username, out var error))
        {
            return ApplicationResult<PageResponse>.Failure(error!);
        }

        var page = await repository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            return NotFound<PageResponse>();
        }

        var role = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (role is not (PageRole.OWNER or PageRole.ADMIN))
        {
            return Forbidden<PageResponse>();
        }

        try
        {
            page.Update(request.Name, username, request.Category, request.Bio, timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ApplicationResult<PageResponse>.Success(await ToResponseAsync(page, actorUserId, role, cancellationToken));
        }
        catch (DbUpdateException)
        {
            return Conflict<PageResponse>("page_username_taken", "This Page username is already in use.");
        }
    }

    public async Task<ApplicationResult<PageResponse>> SetMediaAsync(Guid actorUserId, Guid pageId, SetPageMediaRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = await repository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            return NotFound<PageResponse>();
        }

        var role = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (role is not (PageRole.OWNER or PageRole.ADMIN))
        {
            return Forbidden<PageResponse>();
        }

        var avatarMediaId = request.RemoveAvatar ? null : request.AvatarMediaId ?? page.AvatarMediaId;
        var coverMediaId = request.RemoveCover ? null : request.CoverMediaId ?? page.CoverMediaId;
        var changedMediaIds = new[]
        {
            request.RemoveAvatar ? null : request.AvatarMediaId,
            request.RemoveCover ? null : request.CoverMediaId
        }.OfType<Guid>().Distinct();
        foreach (var mediaId in changedMediaIds)
        {
            var validation = await mediaService.ValidatePageImageAsync(actorUserId, mediaId, cancellationToken);
            if (!validation.Succeeded)
            {
                return ApplicationResult<PageResponse>.Failure(validation.Error!);
            }
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            page.SetMedia(avatarMediaId, coverMediaId, timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult<PageResponse>.Success(await ToResponseAsync(page, actorUserId, role, cancellationToken));
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ApplicationResult> DeleteAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        var page = await repository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            return NotFound();
        }

        if (await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken) != PageRole.OWNER)
        {
            return Forbidden();
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            page.Delete(timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ApplicationResult<PageResponse>> PublishAsync(Guid actorUserId, Guid pageId,
        CancellationToken cancellationToken = default) =>
        await ChangeStatusAsync(actorUserId, pageId, true, cancellationToken);

    public async Task<ApplicationResult<PageResponse>> UnpublishAsync(Guid actorUserId, Guid pageId,
        CancellationToken cancellationToken = default) =>
        await ChangeStatusAsync(actorUserId, pageId, false, cancellationToken);

    public async Task<ApplicationResult> FollowAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        var published = await repository.PublishedPageExistsAsync(pageId, cancellationToken);
        if (!published)
        {
            return NotFound();
        }

        if (!await repository.IsFollowingPageAsync(pageId, actorUserId, cancellationToken))
        {
            repository.AddPageFollower(new PageFollower(pageId, actorUserId, timeProvider.GetUtcNow()));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult> UnfollowAsync(Guid actorUserId, Guid pageId, CancellationToken cancellationToken = default)
    {
        await repository.DeleteFollowerAsync(pageId, actorUserId, cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<PageCursorPageResponse<PageResponse>>> GetMineAsync(Guid actorUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeTimelineCursor(cursor, out var createdAtUtc, out var id))
        {
            return ApplicationResult<PageCursorPageResponse<PageResponse>>.Failure(error ?? InvalidCursor());
        }

        var query = repository.QueryJoinedPages(actorUserId);
        if (createdAtUtc is not null)
        {
            query = query.Where(page => page.CreatedAtUtc < createdAtUtc ||
                page.CreatedAtUtc == createdAtUtc && page.Id.CompareTo(id!.Value) < 0);
        }

        var pages = await query.OrderByDescending(page => page.CreatedAtUtc).ThenByDescending(page => page.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        return ApplicationResult<PageCursorPageResponse<PageResponse>>.Success(
            await ToCursorPageAsync(pages, actorUserId, limit, cancellationToken));
    }

    public async Task<ApplicationResult<PageCursorPageResponse<PageResponse>>> GetFollowingAsync(Guid actorUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeTimelineCursor(cursor, out var followedAtUtc, out var id))
        {
            return ApplicationResult<PageCursorPageResponse<PageResponse>>.Failure(error ?? InvalidCursor());
        }

        var query = from page in repository.QueryPages()
                    join follower in repository.QueryPageFollowers() on page.Id equals follower.PageId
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
        return ApplicationResult<PageCursorPageResponse<PageResponse>>.Success(
            await ToCursorPageAsync(pages, actorUserId, limit, cancellationToken, results.Select(item => item.FollowedAtUtc).ToList()));
    }

    public async Task<ApplicationResult<PageCursorPageResponse<PageResponse>>> DiscoverAsync(string? queryText, string? cursor,
        int limit, Guid? viewerUserId, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeNameCursor(cursor, out var name, out var id))
        {
            return ApplicationResult<PageCursorPageResponse<PageResponse>>.Failure(error ?? InvalidCursor());
        }

        var normalized = queryText?.Trim();
        var query = repository.QueryPublishedPages();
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
        return ApplicationResult<PageCursorPageResponse<PageResponse>>.Success(new PageCursorPageResponse<PageResponse>(
            await ToResponsesAsync(visible, viewerUserId, cancellationToken), nextCursor));
    }

    public async Task<ApplicationResult<PageTimelineResponse>> GetPostsAsync(Guid pageId, Guid? viewerUserId, string? cursor,
        int limit, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeTimelineCursor(cursor, out var createdAtUtc, out var id))
        {
            return ApplicationResult<PageTimelineResponse>.Failure(error ?? InvalidCursor());
        }

        if (!await pagePostAccessService.CanViewPageAsync(pageId, viewerUserId, cancellationToken))
        {
            return NotFound<PageTimelineResponse>();
        }

        var query = repository.QueryPublishedPagePosts(pageId);
        if (createdAtUtc is not null)
        {
            query = query.Where(post => post.CreatedAtUtc < createdAtUtc ||
                post.CreatedAtUtc == createdAtUtc && post.Id.CompareTo(id!.Value) < 0);
        }

        var posts = await query.OrderByDescending(post => post.CreatedAtUtc).ThenByDescending(post => post.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var visible = posts.Take(limit).ToList();
        var next = posts.Count > limit ? EncodeTimelineCursor(visible[^1].CreatedAtUtc, visible[^1].Id) : null;
        return ApplicationResult<PageTimelineResponse>.Success(new(
            await postResponses.LoadResponsesAsync(visible, viewerUserId, cancellationToken), next));
    }

    public async Task<ApplicationResult<PostResponse>> CreatePostAsync(Guid actorUserId, Guid pageId, CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await pagePostAccessService.CanCreatePostAsync(pageId, actorUserId, cancellationToken))
        {
            return Forbidden<PostResponse>();
        }

        return await postsUseCase.CreatePagePostAsync(actorUserId, pageId, request.Content, request.MediaIds ?? [], cancellationToken);
    }

    public async Task<ApplicationResult<Guid>> GetMediaIdAsync(Guid pageId, PageMediaSlot slot, Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var page = await repository.FindActivePageAsync(pageId, cancellationToken);
        if (page is null || !await pagePostAccessService.CanViewPageAsync(pageId, viewerUserId, cancellationToken))
        {
            return NotFound<Guid>();
        }

        var mediaId = slot == PageMediaSlot.AVATAR ? page.AvatarMediaId : page.CoverMediaId;
        return mediaId is null ? NotFound<Guid>() : ApplicationResult<Guid>.Success(mediaId.Value);
    }

    private async Task<ApplicationResult<PageResponse>> ChangeStatusAsync(Guid actorUserId, Guid pageId, bool publish,
        CancellationToken cancellationToken)
    {
        var page = await repository.FindPageForUpdateAsync(pageId, cancellationToken);
        if (page is null)
        {
            return NotFound<PageResponse>();
        }

        if (await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken) != PageRole.OWNER)
        {
            return Forbidden<PageResponse>();
        }

        if (publish) page.Publish(timeProvider.GetUtcNow());
        else page.Unpublish(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<PageResponse>.Success(await ToResponseAsync(page, actorUserId, PageRole.OWNER, cancellationToken));
    }

    private async Task<PageResponse> ToResponseAsync(Page page, Guid? viewerUserId, PageRole? role,
        CancellationToken cancellationToken)
    {
        var followerCount = await repository.CountFollowersAsync(page, cancellationToken);
        var isFollowing = viewerUserId is not null && await repository.QueryPageFollowers().AnyAsync(follower =>
            follower.PageId == page.Id && follower.UserId == viewerUserId.Value, cancellationToken);
        return PagesMapper.ToPageResponse(page, followerCount, isFollowing, role);
    }

    private async Task<IReadOnlyList<PageResponse>> ToResponsesAsync(IReadOnlyList<Page> pages, Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (pages.Count == 0) return [];
        var ids = pages.Select(page => page.Id).ToArray();
        var followers = await repository.LoadFollowersAsync(ids, cancellationToken);
        var following = viewerUserId is null ? new HashSet<Guid>() : (await repository.LoadFollowingAsync(viewerUserId.Value, ids, cancellationToken)).ToHashSet();
        var roles = viewerUserId is null ? new Dictionary<Guid, PageRole>() : await repository.LoadRolesAsync(viewerUserId.Value, ids, cancellationToken);
        return pages.Select(page => PagesMapper.ToPageResponse(page, followers.GetValueOrDefault(page.Id), following.Contains(page.Id),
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
            return await repository.FindActivePageAsync(id, cancellationToken);
        }

        var username = idOrUsername.Trim().ToLowerInvariant();
        return await repository.FindActivePageByUsernameAsync(username, cancellationToken);
    }

    private static bool TryValidatePage(string name, string username, string category, string? bio, out string normalizedUsername,
        out ApplicationError? error)
    {
        try
        {
            normalizedUsername = PageNormalization.NormalizeUsername(username);
            _ = PageNormalization.NormalizeName(name);
            _ = PageNormalization.NormalizeCategory(category);
            _ = PageNormalization.NormalizeBio(bio);
            if (ReservedUsernames.Contains(normalizedUsername))
            {
                error = new ApplicationError("reserved_page_username", "This Page username is reserved.", ApplicationErrorType.VALIDATION);
                return false;
            }
            error = null;
            return true;
        }
        catch (ArgumentException exception)
        {
            normalizedUsername = string.Empty;
            error = new ApplicationError("invalid_page", exception.Message, ApplicationErrorType.VALIDATION);
            return false;
        }
    }
}
