using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Repositories;

public sealed class GroupsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Group>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<Group?> FindGroupForAccessAsync(Guid groupId, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == groupId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<bool> IsActiveMemberAsync(Guid groupId, Guid userId, CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AsNoTracking().AnyAsync(
            member => member.GroupId == groupId && member.UserId == userId,
            cancellationToken);

    internal Task<bool> IsActivePublicGroupAsync(Guid groupId, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().AnyAsync(
            group => group.Id == groupId && group.DeletedAtUtc == null,
            cancellationToken);

    internal IQueryable<Post> ApplyPublicGroupAccess(IQueryable<Post> activePosts) =>
        activePosts.Where(post => dbContext.Groups.Any(group =>
            group.Id == post.ContainerId && group.DeletedAtUtc == null &&
            group.Privacy == GroupPrivacy.PUBLIC));

    internal IQueryable<Post> ApplyMemberGroupAccess(
        IQueryable<Post> activePosts,
        Guid viewerUserId,
        IReadOnlySet<Guid> blockedUserIds) =>
        activePosts.Where(post =>
            (post.AuthorUserId == viewerUserId || !blockedUserIds.Contains(post.AuthorUserId)) &&
            dbContext.Groups.Any(group =>
                group.Id == post.ContainerId && group.DeletedAtUtc == null &&
                (group.Privacy == GroupPrivacy.PUBLIC || dbContext.GroupMembers.Any(member =>
                    member.GroupId == group.Id && member.UserId == viewerUserId))));

    internal IQueryable<Post> QueryPosts() =>
        dbContext.Posts.AsNoTracking();

    internal Task<int> CountMembersAsync(Guid groupId, CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AsNoTracking()
            .CountAsync(member => member.GroupId == groupId, cancellationToken);

    internal Task<GroupMemberRole?> GetMemberRoleAsync(
        Guid groupId,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AsNoTracking()
            .Where(member => member.GroupId == groupId && member.UserId == viewerUserId)
            .Select(member => (GroupMemberRole?)member.Role)
            .SingleOrDefaultAsync(cancellationToken);

    internal IQueryable<Guid> QueryJoinedGroupIds(Guid actorUserId) =>
        dbContext.GroupMembers.AsNoTracking()
            .Where(member => member.UserId == actorUserId)
            .Select(member => member.GroupId);

    internal IQueryable<Post> QueryJoinedGroupPosts(IQueryable<Guid> joinedGroupIds, IReadOnlySet<Guid> blockedUserIds) =>
        dbContext.Posts.AsNoTracking().Where(post =>
            post.DeletedAtUtc == null &&
            post.ContainerType == PostContainerType.GROUP &&
            joinedGroupIds.Contains(post.ContainerId) &&
            !blockedUserIds.Contains(post.AuthorUserId));

    internal Task<Dictionary<Guid, Group>> LoadGroupsAsync(Guid[] groupIds, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking()
            .Where(group => groupIds.Contains(group.Id) && group.DeletedAtUtc == null)
            .ToDictionaryAsync(group => group.Id, cancellationToken);

    internal Task<Dictionary<Guid, GroupMemberRole>> LoadRolesAsync(
        Guid actorUserId,
        Guid[] groupIds,
        CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AsNoTracking()
            .Where(member => member.UserId == actorUserId && groupIds.Contains(member.GroupId))
            .ToDictionaryAsync(member => member.GroupId, member => member.Role, cancellationToken);

    internal Task<bool> HasMembershipAsync(Guid groupId, Guid actorUserId, CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AnyAsync(
                member => member.GroupId == groupId && member.UserId == actorUserId,
                cancellationToken);

    internal Task<bool> HasPendingJoinRequestAsync(Guid groupId, Guid actorUserId, CancellationToken cancellationToken) =>
        dbContext.GroupJoinRequests.AnyAsync(
                request =>
                    request.GroupId == groupId &&
                    request.RequesterUserId == actorUserId &&
                    request.Status == GroupJoinRequestStatus.PENDING,
                cancellationToken);

    internal Task<GroupMember?> FindMembershipForUpdateAsync(
        Guid groupId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.GroupMembers.SingleOrDefaultAsync(
            member => member.GroupId == groupId && member.UserId == actorUserId,
            cancellationToken);

    internal IQueryable<GroupMember> QueryGroupMembers(Guid groupId) =>
        dbContext.GroupMembers.AsNoTracking().Where(member => member.GroupId == groupId);

    internal IQueryable<UserProfile> QueryProfiles(Guid[] memberUserIds) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => memberUserIds.Contains(profile.UserId));

    internal IQueryable<GroupJoinRequest> QueryPendingJoinRequests(Guid groupId) =>
        dbContext.GroupJoinRequests.AsNoTracking().Where(request =>
            request.GroupId == groupId && request.Status == GroupJoinRequestStatus.PENDING);

    internal Task<GroupJoinRequest?> FindJoinRequestForUpdateAsync(
        Guid requestId,
        Guid groupId,
        CancellationToken cancellationToken) =>
        dbContext.GroupJoinRequests.SingleOrDefaultAsync(
            item =>
                item.Id == requestId &&
                item.GroupId == groupId &&
                item.Status == GroupJoinRequestStatus.PENDING,
            cancellationToken);

    internal IOrderedQueryable<GroupRule> QueryRules(Guid groupId) =>
        dbContext.GroupRules.AsNoTracking()
            .Where(rule => rule.GroupId == groupId)
            .OrderBy(rule => rule.SortOrder)
            .ThenBy(rule => rule.Id);

    internal Task<GroupRule?> FindRuleAsync(Guid ruleId, Guid groupId, CancellationToken cancellationToken) =>
        dbContext.GroupRules.SingleOrDefaultAsync(
            item => item.Id == ruleId && item.GroupId == groupId,
            cancellationToken);

    internal IQueryable<Post> QueryGroupPosts(Guid groupId, IReadOnlySet<Guid> blockedUserIds) =>
        dbContext.Posts.AsNoTracking().Where(post =>
            post.DeletedAtUtc == null &&
            post.ContainerType == PostContainerType.GROUP &&
            post.ContainerId == groupId &&
            !blockedUserIds.Contains(post.AuthorUserId));

    internal Task<Post?> FindGroupPostForModerationAsync(Guid postId, Guid groupId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().SingleOrDefaultAsync(
            item =>
                item.Id == postId &&
                item.DeletedAtUtc == null &&
                item.ContainerType == PostContainerType.GROUP &&
                item.ContainerId == groupId,
            cancellationToken);

    internal Task<GroupInvite?> FindInviteForUpdateAsync(
        Guid inviteId,
        Guid groupId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.GroupInvites.SingleOrDefaultAsync(
            item =>
                item.Id == inviteId &&
                item.GroupId == groupId &&
                item.InviteeUserId == actorUserId &&
                item.Status == GroupInviteStatus.PENDING,
            cancellationToken);

    internal Task<Group?> FindActiveGroupAsync(Guid groupId, CancellationToken cancellationToken) =>
        FindAsync(
            group => group.Id == groupId && group.DeletedAtUtc == null, includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<Dictionary<Guid, int>> LoadMemberCountsAsync(
        IEnumerable<Guid> groupIds,
        CancellationToken cancellationToken)
    {
        var ids = groupIds.Distinct().ToArray();
        return ids.Length == 0
            ? []
            : await dbContext.GroupMembers.AsNoTracking()
                .Where(member => ids.Contains(member.GroupId))
                .GroupBy(member => member.GroupId)
                .Select(group => new { GroupId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.GroupId, item => item.Count, cancellationToken);
    }

    internal void AddGroupMember(GroupMember item) =>
        dbContext.GroupMembers.Add(item);

    internal IQueryable<GroupMember> QueryGroupMembers() =>
        dbContext.GroupMembers.AsNoTracking();

    internal IQueryable<Group> QueryGroups() =>
        dbContext.Groups.AsNoTracking();

    internal IQueryable<GroupInvite> QueryGroupInvites() =>
        dbContext.GroupInvites.AsNoTracking();

    internal void AddGroupJoinRequest(GroupJoinRequest item) =>
        dbContext.GroupJoinRequests.Add(item);

    internal void RemoveGroupMember(GroupMember item) =>
        dbContext.GroupMembers.Remove(item);

    internal void AddGroupInvite(GroupInvite item) =>
        dbContext.GroupInvites.Add(item);

    internal void AddGroupRule(GroupRule item) =>
        dbContext.GroupRules.Add(item);

    internal void RemoveGroupRule(GroupRule item) =>
        dbContext.GroupRules.Remove(item);

    internal Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().AnyAsync(user => user.Id == userId, cancellationToken);

    internal Task<bool> HasPendingInvitationAsync(Guid groupId, Guid inviteeUserId, CancellationToken cancellationToken) =>
        dbContext.GroupInvites.AnyAsync(invite => invite.GroupId == groupId &&
            invite.InviteeUserId == inviteeUserId && invite.Status == GroupInviteStatus.PENDING, cancellationToken);
}
