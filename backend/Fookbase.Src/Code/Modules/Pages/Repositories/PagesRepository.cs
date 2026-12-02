using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Repositories;

public sealed class PagesRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Page>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<bool> IsPageMemberAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking().AnyAsync(
            member => member.PageId == pageId && member.UserId == userId, cancellationToken);

    internal Task<PageRole?> GetRoleAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking()
            .Where(member => member.PageId == pageId && member.UserId == userId)
            .Select(member => (PageRole?)member.Role)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<bool> HasPublishingRoleAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking().AnyAsync(member =>
            member.PageId == pageId && member.UserId == userId &&
            (member.Role == PageRole.OWNER || member.Role == PageRole.ADMIN || member.Role == PageRole.EDITOR),
            cancellationToken);

    internal Task<bool> HasModerationRoleAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking().AnyAsync(member =>
            member.PageId == pageId && member.UserId == userId &&
            (member.Role == PageRole.OWNER || member.Role == PageRole.ADMIN || member.Role == PageRole.MODERATOR),
            cancellationToken);

    internal Task<Guid?> FindCommentPageIdAsync(Guid postId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking()
            .Where(post => post.Id == postId && post.DeletedAtUtc == null && post.ContainerType == PostContainerType.PAGE)
            .Select(post => (Guid?)post.ContainerId)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<bool> ActivePageExistsAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().AnyAsync(
            page => page.Id == pageId && page.DeletedAtUtc == null, cancellationToken);

    internal IQueryable<Page> QueryPages() =>
        dbContext.Pages.AsNoTracking().Where(page => page.DeletedAtUtc == null);

    internal IQueryable<Page> QueryVisiblePages(IQueryable<Page> pages, Guid viewerUserId) =>
        pages.Where(page => page.Status == PageStatus.PUBLISHED ||
            dbContext.PageMembers.Any(member =>
                member.PageId == page.Id && member.UserId == viewerUserId));

    internal Task<Page?> FindPageForUpdateAsync(Guid pageId, CancellationToken cancellationToken) =>
        FindAsync(item => item.Id == pageId && item.DeletedAtUtc == null, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<bool> PublishedPageExistsAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().AnyAsync(
            page => page.Id == pageId && page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED, cancellationToken);

    internal Task<bool> IsFollowingPageAsync(Guid pageId, Guid actorUserId, CancellationToken cancellationToken) =>
        dbContext.PageFollowers.AnyAsync(follower => follower.PageId == pageId && follower.UserId == actorUserId, cancellationToken);

    internal Task<int> DeleteFollowerAsync(Guid pageId, Guid actorUserId, CancellationToken cancellationToken) =>
        dbContext.PageFollowers
            .Where(follower => follower.PageId == pageId && follower.UserId == actorUserId)
            .ExecuteDeleteAsync(cancellationToken);

    internal IQueryable<Page> QueryJoinedPages(Guid actorUserId) =>
        from page in dbContext.Pages.AsNoTracking()
        join member in dbContext.PageMembers.AsNoTracking() on page.Id equals member.PageId
        where member.UserId == actorUserId && page.DeletedAtUtc == null
        select page;

    internal IQueryable<Page> QueryPublishedPages() =>
        dbContext.Pages.AsNoTracking().Where(page => page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED);

    internal IQueryable<PageMember> QueryPageMembers(Guid pageId) =>
        dbContext.PageMembers.AsNoTracking().Where(member => member.PageId == pageId);

    internal IQueryable<PageRoleInvitation> QueryReceivedInvitations(Guid actorUserId) =>
        dbContext.PageRoleInvitations.AsNoTracking().Where(invitation =>
            invitation.InviteeUserId == actorUserId && invitation.Status == PageRoleInvitationStatus.PENDING);

    internal Task<PageMember?> FindMemberForUpdateAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.SingleOrDefaultAsync(item => item.PageId == pageId && item.UserId == userId, cancellationToken);

    internal IQueryable<UserProfile> QueryProfile(Guid userId) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => profile.UserId == userId);

    internal IQueryable<Post> QueryPublishedPagePosts(Guid pageId) =>
        dbContext.Posts.AsNoTracking().Where(post => post.ContainerType == PostContainerType.PAGE &&
            post.ContainerId == pageId && post.PostType == PostType.STANDARD && post.DeletedAtUtc == null);

    internal Task<Page?> FindActivePageAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == pageId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<PageRoleInvitation?> FindInvitationForUpdateAsync(
        Guid invitationId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.PageRoleInvitations.SingleOrDefaultAsync(item => item.Id == invitationId &&
            item.InviteeUserId == actorUserId && item.Status == PageRoleInvitationStatus.PENDING, cancellationToken);

    internal Task<int> CountFollowersAsync(Page page, CancellationToken cancellationToken) =>
        dbContext.PageFollowers.AsNoTracking().CountAsync(follower => follower.PageId == page.Id, cancellationToken);

    internal Task<Dictionary<Guid, int>> LoadFollowersAsync(Guid[] ids, CancellationToken cancellationToken) =>
        dbContext.PageFollowers.AsNoTracking().Where(follower => ids.Contains(follower.PageId))
            .GroupBy(follower => follower.PageId).Select(group => new { PageId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.PageId, item => item.Count, cancellationToken);

    internal Task<List<Guid>> LoadFollowingAsync(Guid viewerUserId, Guid[] ids, CancellationToken cancellationToken) =>
        dbContext.PageFollowers.AsNoTracking()
            .Where(follower => follower.UserId == viewerUserId && ids.Contains(follower.PageId))
            .Select(follower => follower.PageId).ToListAsync(cancellationToken);

    internal Task<Dictionary<Guid, PageRole>> LoadRolesAsync(
        Guid viewerUserId,
        Guid[] ids,
        CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking()
            .Where(member => member.UserId == viewerUserId && ids.Contains(member.PageId))
            .ToDictionaryAsync(member => member.PageId, member => member.Role, cancellationToken);

    internal Task<Page?> FindActivePageByUsernameAsync(string username, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().SingleOrDefaultAsync(page => page.Username == username && page.DeletedAtUtc == null,
            cancellationToken);

    internal void AddPageMember(PageMember item) =>
        dbContext.PageMembers.Add(item);

    internal void AddPageFollower(PageFollower item) =>
        dbContext.PageFollowers.Add(item);

    internal IQueryable<PageFollower> QueryPageFollowers() =>
        dbContext.PageFollowers.AsNoTracking();

    internal IQueryable<UserProfile> QueryUserProfiles() =>
        dbContext.UserProfiles.AsNoTracking();

    internal void AddPageRoleInvitation(PageRoleInvitation item) =>
        dbContext.PageRoleInvitations.Add(item);

    internal void RemovePageMember(PageMember item) =>
        dbContext.PageMembers.Remove(item);

    internal Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.Id == userId, cancellationToken);

    internal Task<bool> HasPendingInvitationAsync(Guid pageId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.PageRoleInvitations.AnyAsync(invitation => invitation.PageId == pageId &&
            invitation.InviteeUserId == userId && invitation.Status == PageRoleInvitationStatus.PENDING, cancellationToken);
}
