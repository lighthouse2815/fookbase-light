using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Services;

public sealed class PagePostAccessService(PagesRepository pagesRepository)
{
    public Task<bool> CanViewPageAsync(Guid pageId, Guid? viewerUserId,
        CancellationToken cancellationToken = default) =>
        VisiblePages(viewerUserId).AnyAsync(page => page.Id == pageId, cancellationToken);

    public IQueryable<Post> ApplyPublishedAccess(IQueryable<Post> posts)
    {
        var publishedPages = VisiblePages(null);
        return posts.Where(post =>
            post.DeletedAtUtc == null && post.ContainerType == PostContainerType.PAGE &&
            publishedPages.Any(page => page.Id == post.ContainerId));
    }

    public Task<bool> IsMemberAsync(Guid pageId, Guid userId, CancellationToken cancellationToken = default) =>
        pagesRepository.IsPageMemberAsync(pageId, userId, cancellationToken);

    public Task<PageRole?> GetRoleAsync(Guid pageId, Guid userId, CancellationToken cancellationToken = default) =>
        pagesRepository.GetRoleAsync(pageId, userId, cancellationToken);

    public async Task<bool> CanCreatePostAsync(Guid pageId, Guid userId, CancellationToken cancellationToken = default) =>
        await IsActivePageAsync(pageId, cancellationToken) && await pagesRepository.HasPublishingRoleAsync(pageId, userId, cancellationToken);

    public async Task<bool> CanModeratePostAsync(Guid pageId, Guid userId, CancellationToken cancellationToken = default) =>
        await IsActivePageAsync(pageId, cancellationToken) && await pagesRepository.HasModerationRoleAsync(pageId, userId, cancellationToken);

    public async Task<bool> CanAccessPostAsync(Post post, PostViewerContext? viewer,
        CancellationToken cancellationToken = default) =>
        post.ContainerType == PostContainerType.PAGE &&
        await CanViewPageAsync(post.ContainerId, viewer?.UserId, cancellationToken);

    public async Task<bool> CanParticipateAsync(Post post, PostViewerContext actor,
        CancellationToken cancellationToken = default) =>
        post.ContainerType == PostContainerType.PAGE &&
        await CanViewPageAsync(post.ContainerId, actor.UserId, cancellationToken);

    public async Task<bool> CanModerateCommentAsync(Guid postId, Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var pageId = await pagesRepository.FindCommentPageIdAsync(postId, cancellationToken);
        return pageId is not null && await CanModeratePostAsync(pageId.Value, actorUserId, cancellationToken);
    }

    private Task<bool> IsActivePageAsync(Guid pageId, CancellationToken cancellationToken) =>
        pagesRepository.ActivePageExistsAsync(pageId, cancellationToken);

    private IQueryable<Page> VisiblePages(Guid? viewerUserId)
    {
        var pages = pagesRepository.QueryPages();
        return viewerUserId is null
            ? pages.Where(page => page.Status == PageStatus.PUBLISHED)
            : pagesRepository.QueryVisiblePages(pages, viewerUserId.Value);
    }
}
